using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // Where a turret's ballista turns, in the model's frame, and which way is straight out from its side.
    internal struct TurretSpot {
        public Vector3 Pivot;
        public float Side;
        public float Scale;
        public int Level;

        internal TurretSpot Moved(Vector3 offset) => new TurretSpot { Pivot = Pivot + offset, Side = Side, Scale = Scale, Level = Level };
    }

    // The post stands just outside a side's top edge so the ballista can turn almost straight fore and aft along the
    // hull and tilt down at a serpent alongside.
    internal static class Turrets {
        internal const int Most = 4;
        // Either side of straight out from its side, and down and up from level.
        internal const float YawLimit = 85f;
        internal const float PitchDown = 75f;
        internal const float PitchUp = 35f;
        // The game's ballista: its bow's width, and how far below where its bow turns its neck stands on the base.
        private const float BowWidth = 3.6f;
        internal const float NeckDrop = 0.32f;
        private const float Grid = 0.25f;
        private const float AimReach = 2.5f;
        private const float SideX = 0.3f;
        // The post stands this far out from the wale, and the ballista's neck this high over the side's top edge.
        private const float Outboard = 0.12f;
        private const float Rise = 0.35f;
        private const float FootClearance = 0.6f;

        internal static float LengthPer => Mathf.Max(1f, ValConfig.LengthPerTurret.Value);

        internal static int Allowed(float shipLength) => Mathf.Clamp(Mathf.FloorToInt(shipLength / LengthPer + 0.001f), 0, Most);

        internal static float Scale(TierShape shape) => 0.38f + 0.03f * shape.Level;

        // How far along the side a turret keeps everything else on that side clear of its post and its bow.
        internal static float Clearance(TierShape shape) => BowWidth * Scale(shape) * 0.5f + 0.1f;

        private static float PostHalf(TierShape shape) => 0.08f + 0.008f * shape.Level;

        internal static float SideOf(PartRecord turret) => Mathf.Abs(turret.X) >= SideX ? Mathf.Sign(turret.X) : 0f;

        internal static List<(float z, float clear)> On(ShipModel m, float side) =>
            m.Of(PartRole.Turret).Where(t => SideOf(t) == side).Select(t => (t.Z, Clearance(t.Shape))).ToList();

        private static bool Fits(ShipModel m, float z) =>
            z >= m.KeelMin + 0.5f && z <= m.KeelMax - 0.5f && m.Covered(PartRole.Hull, z - 0.05f, z + 0.05f);

        internal static TurretSpot? SpotOf(ShipModel m, PartRecord turret) {
            float side = SideOf(turret);
            if (m.HasKeel == false || side == 0f || Fits(m, turret.Z) == false) {
                return null;
            }
            return Spot(m, turret.Shape, side, turret.Z);
        }

        private static TurretSpot Spot(ShipModel m, TierShape shape, float side, float z) {
            (Vector2 top, Vector2 _, Vector2 _, float wale, float edge) = PartBuilder.SideTop(m, z);
            float x = top.x + wale + Outboard + PostHalf(shape);
            return new TurretSpot { Pivot = new Vector3(side * x, edge + Rise + 0.05f + NeckDrop * Scale(shape), z), Side = side, Scale = Scale(shape), Level = shape.Level };
        }

        internal static Vector2? Snap(ShipModel m, PartDef def, Vector3 aim, out string why) {
            why = null;
            if (m.Parts.Count >= ValConfig.MaxPartsPerShip.Value) {
                why = "$sb_msg_partcap";
                return null;
            }
            if (m.HasKeel == false) {
                why = "$sb_msg_needkeel";
                return null;
            }
            int allowed = Allowed(m.BowTip - m.SternTip);
            if (m.Count(PartRole.Turret) >= allowed) {
                why = $"$sb_msg_turretroom ({m.Count(PartRole.Turret)} / {allowed}, {LengthPer:0.#} m)";
                return null;
            }
            float clear = Clearance(def.Shape);
            List<float> feet = Masts.SideFeet(m);
            float near = Mathf.Round(aim.z / Grid) * Grid;
            Vector2? best = null;
            float bestDistance = float.MaxValue;
            foreach (float side in new[] { 1f, -1f }) {
                List<(float z, float clear)> turrets = On(m, side);
                List<float> lights = Ladders.SideLights(m, side);
                List<float> ladders = Ladders.On(m, side);
                for (float z = near - 3f; z <= near + 3f + 0.001f; z += Grid) {
                    if (Fits(m, z) == false || turrets.Any(t => Mathf.Abs(t.z - z) < t.clear + clear - 0.01f) || feet.Any(f => Mathf.Abs(f - z) < FootClearance)
                        || Oars.Near(m, z, clear + 0.1f) || m.Open(side, z, clear + 0.1f) || lights.Any(l => Mathf.Abs(l - z) < clear) || ladders.Any(l => Mathf.Abs(l - z) < Ladders.Clearance(clear * 2f))) {
                        continue;
                    }
                    TurretSpot spot = Spot(m, def.Shape, side, z);
                    float distance = (spot.Pivot - aim).magnitude;
                    if (distance < bestDistance) {
                        bestDistance = distance;
                        best = new Vector2(side * PartBuilder.SideTop(m, z).top.x, z);
                    }
                }
            }
            if (best == null || bestDistance > AimReach) {
                why = "$sb_msg_noturretroom";
                return null;
            }
            return best;
        }

        // The ballista itself is the game's, shown on the post's head by SiegeLooks.
        internal static void Build(PartGeometry g, ShipModel m, PartRecord p) {
            TierShape shape = p.Shape;
            float t = PostHalf(shape);
            bool rope = Fittings.Roped(shape);
            MeshData dark = g.Mesh(MatKind.Dark);
            MeshData fitting = g.Mesh(rope ? MatKind.Rope : MatKind.Metal);
            TurretSpot spot;
            float foot;
            if (SpotOf(m, p) is TurretSpot on) {
                spot = on;
                float s = on.Side;
                float z = p.Z;
                (Vector2 top, Vector2 _, Vector2 _, float wale, float edge) = PartBuilder.SideTop(m, z);
                float x = Mathf.Abs(on.Pivot.x);
                foot = edge - 0.6f;
                dark.Beam(new Vector3(s * (top.x - 0.12f), edge + 0.06f, z), new Vector3(s * (x + t), edge + 0.06f, z), Vector3.up, t * 2f, 0.12f);
                float kneeY = edge - 0.75f;
                float hull = HullMath.WidthAt(m.Outline(z), kneeY) + wale * 0.5f;
                dark.Beam(new Vector3(s * x, foot + 0.2f, z), new Vector3(s * hull, kneeY - 0.2f, z), Vector3.forward, t * 1.4f, t * 1.4f);
                fitting.Cylinder(new Vector3(s * x, edge + 0.02f, z), 0.08f, t * 1.45f, 4, 1f, capped: false, phase: Mathf.PI / 4f);
            } else {
                spot = new TurretSpot { Pivot = new Vector3(0f, 0.12f + Rise + 0.05f + NeckDrop * Scale(shape), 0f), Side = 1f, Scale = Scale(shape), Level = shape.Level };
                foot = 0.12f;
                dark.Beam(new Vector3(-0.3f, 0.06f, 0f), new Vector3(0.3f, 0.06f, 0f), Vector3.up, 0.6f, 0.12f);
            }
            Vector3 head = new Vector3(spot.Pivot.x, spot.Pivot.y - NeckDrop * spot.Scale - 0.05f, spot.Pivot.z);
            dark.Beam(new Vector3(head.x, foot, head.z), head, Vector3.forward, t * 2f, t * 2f);
            fitting.Cylinder(head - Vector3.up * 0.16f, 0.07f, t * 1.45f, 4, 1f, capped: false, phase: Mathf.PI / 4f);
            g.Mesh(rope ? MatKind.Dark : MatKind.Metal).Cylinder(head, 0.05f, t * 1.7f, 10, 1f, capped: true);
            g.Turret = spot;
            float reach = Mathf.Max(t * 2f + 0.2f, BowWidth * spot.Scale * 0.35f);
            float crown = spot.Pivot.y + 0.3f * spot.Scale;
            g.Box(new Vector3(head.x, (foot + crown) * 0.5f, head.z), new Vector3(reach, crown - foot, reach), Quaternion.identity);
        }
    }
}
