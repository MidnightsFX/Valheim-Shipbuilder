using Shipbuilder.modules.Parts;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // Where a catapult's frame stands, in the model's frame: the middle of its turntable's top.
    internal struct CatapultSpot {
        public Vector3 Base;
        public float Scale;
        public int Level;

        internal CatapultSpot Moved(Vector3 offset) => new CatapultSpot { Base = Base + offset, Scale = Scale, Level = Level };
    }

    // The game's catapult, without its wheels and legs, on a turntable on the deck. Only a ship long enough for two
    // or more masts takes one, in place of its foremast: it stands ahead of every mast and takes one mast's room.
    internal static class Catapults {
        internal static readonly int[] Tiers = { 6, 7 };
        // How far either way from straight ahead the crew may turn it: its shot rises clear of the masts only off the
        // stern quarters.
        internal const float TurnLimit = 135f;
        private const float Grid = 0.25f;
        private const float TableHeight = 0.22f;
        // The game's catapult frame: how far its footprint reaches from the middle of its turntable.
        private const float FrameReach = 2.9f;

        internal static float Scale(TierShape shape) => 0.72f + 0.04f * (shape.Level - Tiers[0]);

        internal static float Radius(TierShape shape) => FrameReach * Scale(shape);

        internal const int MastsNeeded = 2;

        internal static bool Room(ShipModel m) => Masts.Allowed(m.BowTip - m.SternTip) >= MastsNeeded;

        internal static int MastsLeft(ShipModel m) => Masts.Allowed(m.BowTip - m.SternTip) - m.Count(PartRole.Catapult);

        internal static float? Snap(ShipModel m, PartDef def, float raw, out string why) {
            why = null;
            if (m.Count(PartRole.Catapult) > 0) {
                why = "$sb_msg_onlyone";
                return null;
            }
            if (Room(m) == false) {
                why = $"$sb_msg_catapultroom ({Masts.LengthPerMast * MastsNeeded:0.#} m)";
                return null;
            }
            if (m.Count(PartRole.Mast) >= Masts.Allowed(m.BowTip - m.SternTip)) {
                why = "$sb_msg_catapultmasts";
                return null;
            }
            float r = Radius(def.Shape);
            float z = Mathf.Round(raw / Grid) * Grid;
            if (m.Of(PartRole.Mast).Any()) {
                z = Mathf.Max(z, Mathf.Ceil((m.Of(PartRole.Mast).Max(p => p.Z) + Masts.Spacing) / Grid) * Grid);
            }
            if (z > m.KeelMax - r * 0.5f) {
                why = "$sb_msg_catapultahead";
                return null;
            }
            if (m.DeckCovers(z - r * 0.5f) == false || m.DeckCovers(z) == false || m.DeckCovers(z + r * 0.5f) == false) {
                why = "$sb_msg_needdeck";
                return null;
            }
            bool OverHelm(PartRecord helm) {
                (float zMin, float zMax, float _) = Helms.Footprint(m, helm);
                return z - r < zMax && z + r > zMin;
            }
            if (m.FloorHalfWidth(z) < r * 0.7f || m.Parts.Where(p => p.Def.OnDeck).Any(p => Stowage.Gap(p.Def, new Vector2(p.X, p.Z), new Vector2(0f, z)) < r)
                || m.Of(PartRole.Helm).Any(OverHelm) || Ramps.Lands(m, 0f, z, r) || m.Of(PartRole.Oars).Any(o => Mathf.Abs(o.Z - z) <= r + 0.3f)) {
                why = "$sb_msg_noroom";
                return null;
            }
            return z;
        }

        internal static bool Fits(ShipModel m, PartRecord catapult) =>
            Room(m) && m.Count(PartRole.Mast) <= MastsLeft(m) && m.Of(PartRole.Mast).All(p => p.Z <= catapult.Z - Masts.Spacing + 0.01f);

        internal static void Build(PartGeometry g, ShipModel m, PartRecord p) {
            float s = Scale(p.Shape);
            float r = Radius(p.Shape) * 0.78f;
            float floor = m.HasKeel ? m.FloorAt(p.Z) : 0f;
            Vector3 foot = new Vector3(0f, floor, p.Z);
            g.Mesh(MatKind.Dark).Cylinder(foot, TableHeight, r, 16, 1f, capped: true);
            g.Mesh(MatKind.Metal).Cylinder(foot + Vector3.up * (TableHeight - 0.07f), 0.08f, r + 0.03f, 16, 1f);
            g.Mesh(MatKind.Metal).Cylinder(foot + Vector3.up * TableHeight, 0.06f, 0.3f * s, 8, 1f, capped: true);
            g.Catapult = new CatapultSpot { Base = foot + Vector3.up * TableHeight, Scale = s, Level = p.Shape.Level };
            g.Box(foot + Vector3.up * TableHeight * 0.5f, new Vector3(r * 1.4f, TableHeight, r * 1.4f), Quaternion.identity);
            // The frame, standing as built: a launched ship turns its own box with the frame (ShipGuns).
            g.Box(foot + new Vector3(0f, TableHeight + 1.3f * s, 0.3f * s), new Vector3(3.2f * s, 2.4f * s, 4.3f * s), Quaternion.identity, buildOnly: true);
        }
    }
}
