using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // A shield row hangs shields along nearly the whole of one side, as a longship's crew hung theirs: on the
    // outside, with their upper part showing above the side's top edge, each one's fore edge over the next one's
    // aft edge. The row runs on into the bow and stern, turning with the side as it narrows, and leaves a gap
    // where a brace, a side light or a ladder comes down or a ramp opens. The piece stands on the slipway at the side's top edge, so it
    // keeps its side and the row follows the ship as it changes. Shields are sized to the side they hang on, and
    // spaced by the width of the shield the row shows. On a ship with oars they hang wholly under the edge the oars
    // work over.
    internal static class Shields {
        private const float AimReach = 2.5f;
        private const float EndGap = 0.15f;
        // How far along the bow or stern the row's last shield reaches.
        private const float EndShare = 0.6f;
        // Of each shield's height, how much shows above the side's top edge.
        private const float Showing = 0.3f;
        // Of each shield's width, how much the next one covers.
        private const float Overlap = 0.1f;
        // How finely the row looks along the side for the stretches left clear for its shields.
        private const float Step = 0.05f;
        // Turned so the fore edge stands out over the next shield's aft edge, which keeps overlapping shields from
        // cutting through each other.
        private const float Tilt = 6f * Mathf.Deg2Rad;

        internal static float Diameter(ShipModel m, TierShape shape) =>
            Mathf.Clamp(0.4f + 0.24f * (m.HasKeel ? m.DepthAt(m.Mid) : shape.Depth + shape.StrakeHeight), 0.6f, 2f);

        internal static float Spacing(float diameter, TierShape shape, int look) =>
            diameter * ShieldLooks.Across(look, shape.Level) * (1f - Overlap);

        // The side a row hangs on, or 0 when nothing there holds it: the ship has no keel or no room for a
        // shield, or another row already hangs on that side.
        internal static float SideOf(ShipModel m, PartRecord row) {
            if (m.HasKeel == false || Mathf.Abs(row.X) < 0.3f) {
                return 0f;
            }
            float side = Mathf.Sign(row.X);
            PartRecord first = m.Of(PartRole.Shields).First(r => Mathf.Abs(r.X) >= 0.3f && Mathf.Sign(r.X) == side);
            return first == row && Along(m, row.Shape, row.Look, side).Count > 0 ? side : 0f;
        }

        // Where along the side a row's shields hang: evenly along each stretch the braces, side lights and ladders
        // leave clear, every stretch spaced alike and its shields centred in it.
        internal static List<float> Along(ShipModel m, TierShape shape, int look, float side) {
            float d = Diameter(m, shape);
            float spacing = Spacing(d, shape, look);
            float lo = m.Stern != null ? m.KeelMin - Mathf.Max(0f, m.Stern.Shape.SternLength * EndShare - d * 0.5f) : m.KeelMin + d * 0.5f + EndGap;
            float hi = m.Bow != null ? m.KeelMax + Mathf.Max(0f, m.Bow.Shape.BowLength * EndShare - d * 0.5f) : m.KeelMax - d * 0.5f - EndGap;
            List<float> zs = new List<float>();
            if (hi < lo) {
                return zs;
            }
            // Shrouds rise inboard from the top edge, behind the shields; braces come down from the yard's ends,
            // outboard of the side, and would cut through a shield.
            List<float> feet = m.Of(PartRole.Sail).Select(s => Masts.BraceFoot(m, s)).ToList();
            List<float> lights = Ladders.SideLights(m, side);
            List<float> ladders = Ladders.On(m, side);
            List<(float z, float clear)> turrets = Turrets.On(m, side);
            bool Free(float z) {
                float a = Mathf.Max(z - d * 0.5f, m.KeelMin);
                float b = Mathf.Min(z + d * 0.5f, m.KeelMax);
                return (b <= a || m.Covered(PartRole.Hull, a, b)) && feet.All(f => Mathf.Abs(f - z) > d * 0.45f) && lights.All(l => Mathf.Abs(l - z) > d * 0.55f)
                    && ladders.All(l => Mathf.Abs(l - z) > Ladders.Clearance(d)) && turrets.All(t => Mathf.Abs(t.z - z) > t.clear + d * 0.5f)
                    && m.Open(side, z, d * 0.5f + 0.05f) == false;
            }
            int steps = Mathf.CeilToInt((hi - lo) / Step);
            float? from = null;
            float to = lo;
            for (int k = 0; k <= steps + 1; k++) {
                float z = Mathf.Min(lo + k * Step, hi);
                if (k <= steps && Free(z)) {
                    from ??= z;
                    to = z;
                    continue;
                }
                if (from is float a) {
                    int count = Mathf.FloorToInt((to - a) / spacing + 0.001f) + 1;
                    float first = (a + to) * 0.5f - (count - 1) * 0.5f * spacing;
                    for (int i = 0; i < count; i++) {
                        zs.Add(first + i * spacing);
                    }
                    from = null;
                }
            }
            return zs;
        }

        // The side nearest `aim` (in the model's frame) with room for a row of `def`, as where the piece stands:
        // on that side's top edge midway along the keel. Null, with the reason, when neither side can take it.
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
            float z = Mathf.Clamp(aim.z, m.KeelMin, m.KeelMax);
            Vector2 top = PartBuilder.SideTop(m, z).top;
            float side = aim.x >= 0f ? 1f : -1f;
            if ((new Vector2(side * top.x, top.y) - new Vector2(aim.x, aim.y)).magnitude > AimReach) {
                why = "$sb_msg_noshieldroom";
                return null;
            }
            if (m.Of(PartRole.Shields).Any(r => Mathf.Abs(r.X) >= 0.3f && Mathf.Sign(r.X) == side)) {
                why = "$sb_msg_shieldside";
                return null;
            }
            if (Along(m, def.Shape, 0, side).Count == 0) {
                why = "$sb_msg_noshieldroom";
                return null;
            }
            float mid = Mathf.Round((m.KeelMin + m.KeelMax) * 0.5f / 0.25f) * 0.25f;
            return new Vector2(side * PartBuilder.SideTop(m, mid).top.x, mid);
        }

        internal static void Build(PartGeometry g, ShipModel m, PartRecord p) {
            float d = Diameter(m, p.Shape);
            float spacing = Spacing(d, p.Shape, p.Look);
            g.Look = p.Look;
            float side = SideOf(m, p);
            if (side == 0f) {
                // With nothing to hang from, as on land or in its icon, three shields stand on a rail of their own.
                float rail = d * 0.5f + 0.1f;
                g.Mesh(MatKind.Dark).Beam(new Vector3(p.X - 0.08f, rail, p.Z - spacing * 1.6f), new Vector3(p.X - 0.08f, rail, p.Z + spacing * 1.6f), Vector3.up, 0.06f, 0.1f);
                for (int i = -1; i <= 1; i++) {
                    g.Shields.Add(new ShieldSpot { Back = new Vector3(p.X - 0.04f, rail, p.Z + i * spacing), Normal = Vector3.right, Up = Vector3.up, Diameter = d });
                }
                g.Box(new Vector3(p.X, rail, p.Z), new Vector3(0.3f, d, spacing * 2f + d), Quaternion.identity);
                return;
            }
            List<float> zs = Along(m, p.Shape, p.Look, side);
            Vector3 TopAt(float z) {
                Vector2 t = PartBuilder.SideTop(m, z).top;
                return new Vector3(side * t.x, t.y, z);
            }
            float showing = m.Count(PartRole.Oars) > 0 ? -0.1f / d : Showing;
            foreach (float z in zs) {
                (Vector2 top, _, Vector2 down, float wale, float edge) = PartBuilder.SideTop(m, z);
                // The side's own face, which turns inwards along the bow and stern.
                Vector3 forward = (TopAt(z + 0.05f) - TopAt(z - 0.05f)).normalized;
                Vector3 slope = new Vector3(side * down.x, down.y, 0f);
                Vector3 n = Vector3.Cross(forward, slope).normalized * side;
                Vector3 up = Vector3.ProjectOnPlane(-slope, n).normalized;
                // Far enough down the side that the shield's top stands its share above the edge.
                float along = (edge + d * (showing - 0.5f) - top.y) / down.y;
                g.Shields.Add(new ShieldSpot {
                    Back = TopAt(z) + slope * along + n * (wale + 0.02f + d * 0.5f * Mathf.Sin(Tilt)),
                    Normal = n * Mathf.Cos(Tilt) - forward * Mathf.Sin(Tilt),
                    Up = up,
                    Diameter = d,
                });
            }
            // Only to aim at and take down on the slipway, so it keeps to the strip above the edge where it is not
            // in the way of aiming into the ship; a launched ship's shields are not in anyone's way.
            (Vector2 mid, _, _, float midWale, float midEdge) = PartBuilder.SideTop(m, p.Z);
            g.Box(new Vector3(side * (mid.x + midWale + 0.12f), midEdge + d * Showing * 0.5f, (zs.First() + zs.Last()) * 0.5f),
                new Vector3(0.25f, d * Showing + 0.05f, zs.Last() - zs.First() + d), Quaternion.identity, buildOnly: true);
        }
    }
}
