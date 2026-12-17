using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // Where a ladder climbs, in the model's frame: down the middle between its sides, from `Path[0]` on the side's
    // top edge to its foot under the waterline, landing a player on the floor at `Deck` facing `Facing`.
    internal struct ClimbSpot {
        public Vector3[] Path;
        public Vector3 Deck;
        public Vector3 Facing;

        public Vector3 Head => Path[0];
        public Vector3 Foot => Path[Path.Length - 1];

        internal ClimbSpot Moved(Vector3 offset) => new ClimbSpot { Path = Path.Select(p => p + offset).ToArray(), Deck = Deck + offset, Facing = Facing };
    }

    // A ladder hangs over the top edge of a side and down the outside past the waterline, lying against the hull as
    // the Drakkar's does, so a player in the water can climb back aboard. A ship takes one on each side, and more on
    // each side as it grows longer. A ladder finds its place again from where it stands, so it follows its side when
    // the ship around it changes.
    internal static class Ladders {
        internal const int Most = 3;
        internal const float Reach = 2.5f;
        private const float Grid = 0.25f;
        private const float AimReach = 2.5f;
        private const float HalfWidth = 0.25f;
        private const float Spacing = 1.5f;
        private const float FootClearance = 0.45f;
        internal const float LightClearance = 0.6f;
        private const float RungStep = 0.3f;
        // A swimmer floats with their feet well under the surface, so a ladder ending this far under the
        // waterline is within their reach.
        private const float UnderWater = 0.45f;
        private const float SideX = 0.3f;
        // How far the middle of a ladder's sides stands off the hull: clear of the wale and its studs at the top,
        // and of the lapped planks below.
        private const float OffPlanks = 0.08f;
        // Where the hull turns in under the ship more steeply than this, the ladder leaves it and hangs straight.
        private static readonly float Steepest = Mathf.Tan(55f * Mathf.Deg2Rad);
        private const float Step = 0.12f;

        internal static int PerSide(ShipModel m) =>
            Mathf.Clamp(1 + Mathf.FloorToInt((m.BowTip - m.SternTip) / Mathf.Max(1f, ValConfig.LengthPerLadder.Value) + 0.001f), 1, Most);

        internal static float SideOf(PartRecord ladder) => Mathf.Abs(ladder.X) >= SideX ? Mathf.Sign(ladder.X) : 0f;

        internal static List<float> On(ShipModel m, float side) =>
            m.Of(PartRole.Ladder).Where(p => SideOf(p) == side).Select(p => p.Z).ToList();

        internal static ClimbSpot? SpotOf(ShipModel m, PartRecord ladder) {
            float side = SideOf(ladder);
            return m.HasKeel && side != 0f ? Spot(m, side, ladder.Z) : null;
        }

        private static ClimbSpot? Spot(ShipModel m, float side, float z) {
            if (z < m.KeelMin + 0.4f || z > m.KeelMax - 0.4f || m.Covered(PartRole.Hull, z - HalfWidth, z + HalfWidth) == false) {
                return null;
            }
            Vector2[] outline = m.Outline(z);
            // The side under either rail, where the hull narrows towards an end.
            Vector2[] widest = (Vector2[])outline.Clone();
            foreach (float dz in new[] { -HalfWidth, HalfWidth }) {
                Vector2[] there = m.Outline(z + dz);
                for (int i = 0; i < widest.Length; i++) {
                    if (there[i].x > widest[i].x) {
                        widest[i] = there[i];
                    }
                }
            }
            float floor = m.FloorAt(z);
            float ledge = m.LedgeAt(z) > 0f ? m.LedgeWidth(z) : 0f;
            float inboard = Mathf.Max(0f, HullMath.WidthAt(outline, floor + 0.5f) - ledge - 0.6f);
            return new ClimbSpot {
                Path = Down(m, z, widest).Select(p => new Vector3(side * p.x, p.y, z)).ToArray(),
                Deck = new Vector3(side * inboard, floor + 0.05f, z),
                Facing = new Vector3(-side, 0f, 0f),
            };
        }

        // From over the top edge down the outside of the side's outline, standing off it, to under the waterline.
        private static List<Vector2> Down(ShipModel m, float z, Vector2[] outline) {
            (Vector2 top, _, _, float wale, float edge) = PartBuilder.SideTop(m, z);
            float foot = Mathf.Max(ShipStats.DraftOf(m.DepthAt(m.Mid)) - UnderWater, -0.2f);
            int last = outline.Length - 1;
            while (last > 1 && (outline[last] - outline[last - 1]).sqrMagnitude < 1e-6f) {
                last--;
            }
            Vector2 Normal(Vector2 a, Vector2 b) {
                Vector2 d = (b - a).normalized;
                return new Vector2(d.y, -d.x);
            }
            Vector2 At(int i) {
                Vector2 sum = Vector2.zero;
                if (i > 0) {
                    sum += Normal(outline[i - 1], outline[i]);
                }
                if (i < last) {
                    sum += Normal(outline[i], outline[i + 1]);
                }
                return sum.normalized;
            }
            float Off(float along) => Mathf.Lerp(wale + 0.04f, OffPlanks, Mathf.InverseLerp(0.15f, 0.45f, along));

            List<Vector2> path = new List<Vector2> { new Vector2((top + At(last) * Off(0f)).x, edge + 0.04f) };
            float down = 0f;
            for (int i = last; i >= 1; i--) {
                Vector2 above = i == last ? top : outline[i];
                Vector2 below = outline[i - 1];
                float drop = above.y - below.y;
                if (drop < 1e-3f || Mathf.Abs(below.x - above.x) > drop * Steepest) {
                    break;
                }
                float length = (below - above).magnitude;
                float end = below.y <= foot ? (above.y - foot) / drop : 1f;
                int steps = Mathf.Max(1, Mathf.CeilToInt(length * end / Step));
                for (int s = path.Count == 1 ? 0 : 1; s <= steps; s++) {
                    float t = end * s / steps;
                    path.Add(Vector2.Lerp(above, below, t) + Vector2.Lerp(At(i), At(i - 1), t).normalized * Off(down + length * t));
                }
                down += length;
                if (end < 1f) {
                    return path;
                }
            }
            Vector2 low = path[path.Count - 1];
            if (low.y > foot + 0.01f) {
                path.Add(new Vector2(low.x, foot));
            }
            return path;
        }

        // Where a ladder nearest `aim` (in the model's frame) may hang: on the aimed-at side's top edge, clear of
        // the side's other ladders, of where rigging comes down and of its lights. Null, with the reason, when it
        // cannot.
        internal static Vector2? Snap(ShipModel m, Vector3 aim, out string why) {
            why = null;
            if (m.Parts.Count >= ValConfig.MaxPartsPerShip.Value) {
                why = "$sb_msg_partcap";
                return null;
            }
            if (m.HasKeel == false) {
                why = "$sb_msg_needkeel";
                return null;
            }
            float side = aim.x >= 0f ? 1f : -1f;
            List<float> taken = On(m, side);
            if (taken.Count >= PerSide(m)) {
                why = "$sb_msg_ladderside";
                return null;
            }
            List<float> feet = Masts.SideFeet(m);
            List<float> lights = SideLights(m, side);
            List<(float z, float clear)> turrets = Turrets.On(m, side);
            float near = Mathf.Round(aim.z / Grid) * Grid;
            float best = float.MaxValue;
            Vector2? at = null;
            for (float z = near - 3f; z <= near + 3f + 0.001f; z += Grid) {
                if (taken.Any(t => Mathf.Abs(t - z) < Spacing - 0.01f) || feet.Any(f => Mathf.Abs(f - z) < FootClearance)
                    || Oars.Near(m, z, Oars.LadderClearance) || m.Open(side, z, 0.45f) || lights.Any(l => Mathf.Abs(l - z) < LightClearance) || turrets.Any(t => Mathf.Abs(t.z - z) < t.clear + HalfWidth + 0.05f)
                    || !(Spot(m, side, z) is ClimbSpot spot)) {
                    continue;
                }
                // A player may look at any part of the side the ladder would hang down.
                float distance = (Nearest(spot.Path, aim) - aim).magnitude;
                if (distance < best) {
                    best = distance;
                    at = new Vector2(side * PartBuilder.SideTop(m, z).top.x, z);
                }
            }
            if (at == null || best > AimReach) {
                why = "$sb_msg_noladderroom";
                return null;
            }
            return at;
        }

        // Where a side's lights stand along it.
        internal static List<float> SideLights(ShipModel m, float side) =>
            m.Parts.Where(p => p.Def.IsLight).Select(p => Lights.MountOf(m, p))
                .Where(mount => mount != null && mount.Value.Kind == MountKind.Side && Mathf.Sign(mount.Value.Side) == side)
                .Select(mount => mount.Value.Anchor.y).ToList();

        // How close to a ladder a shield or a side light may hang.
        internal static float Clearance(float width) => HalfWidth + width * 0.5f + 0.05f;

        internal static void Build(PartGeometry g, ShipModel m, PartRecord p) {
            // Whatever piece it was built as, it is made like the hull it hangs on: rope on a Meadows one.
            TierShape look = m.Of(PartRole.Hull).FirstOrDefault(h => p.Z >= h.ZMin - 0.01f && p.Z <= h.ZMax + 0.01f)?.Shape ?? p.Shape;
            g.Wood = look.Wood;
            g.Metal = look.Metal;
            g.Level = look.Level;
            bool rope = Fittings.Roped(look);
            ClimbSpot? spot = SpotOf(m, p);
            // With nothing to hang from, as on land or in its icon, it stands upright on its own.
            Vector3[] path = spot?.Path ?? new[] { new Vector3(p.X, 1.8f, p.Z), new Vector3(p.X, 0f, p.Z) };
            g.Climb = spot;
            float side = spot == null ? 0f : SideOf(p);
            MeshData rails = g.Mesh(rope ? MatKind.Rope : MatKind.Dark);
            MeshData rungs = g.Mesh(MatKind.Dark);
            Vector3[] outward = new Vector3[path.Length];
            for (int i = 0; i < path.Length; i++) {
                Vector3 along = path[Mathf.Min(i + 1, path.Length - 1)] - path[Mathf.Max(i - 1, 0)];
                outward[i] = Vector3.Cross(Vector3.forward, along).normalized * (side == 0f ? 1f : side);
            }
            float[] sizes = Enumerable.Repeat(rope ? 0.044f : 0.055f, path.Length).ToArray();
            foreach (float dz in new[] { -HalfWidth, HalfWidth }) {
                Vector3 across = Vector3.forward * dz;
                rails.Timber(path.Select(q => q + across).ToArray(), outward, sizes, rope ? 1f : 0.5f, Vector3.forward);
                if (side != 0f) {
                    // Over the top edge and down inside it, which is what holds it.
                    Vector2 top = PartBuilder.SideTop(m, path[0].z).top;
                    Vector3 over = path[0] + across;
                    Vector3 inside = new Vector3(side * (top.x - 0.16f), over.y, over.z);
                    MeshData hook = g.Mesh(rope ? MatKind.Rope : MatKind.Metal);
                    if (rope) {
                        hook.Rod(over, inside, 0.022f, 6, 1f);
                        hook.Rod(inside, inside - Vector3.up * 0.3f, 0.022f, 6, 1f);
                    } else {
                        hook.Beam(over, inside, Vector3.up, 0.04f, 0.03f);
                        hook.Beam(inside, inside - Vector3.up * 0.18f, Vector3.right, 0.04f, 0.03f);
                    }
                }
            }
            float length = 0f;
            for (int i = 0; i + 1 < path.Length; i++) {
                length += Vector3.Distance(path[i], path[i + 1]);
            }
            float overTop = spot == null ? 0f : Vector3.Distance(path[0], path[1]);
            for (float s = length - 0.12f; s > overTop + 0.1f; s -= RungStep) {
                (Vector3 at, Vector3 dir) = Along(path, s);
                Vector3 normal = Vector3.Cross(Vector3.forward, dir).normalized;
                rungs.Beam(at - Vector3.forward * (HalfWidth + 0.03f), at + Vector3.forward * (HalfWidth + 0.03f), normal, 0.035f, 0.05f);
            }
            (Vector3 center, Vector3 size, Quaternion rotation) = Bounds(path);
            g.Box(center, size, rotation, buildOnly: true);
        }

        // The point `s` metres down the path from its head, and the way down there.
        private static (Vector3, Vector3) Along(Vector3[] path, float s) {
            for (int i = 0; i + 1 < path.Length; i++) {
                float l = Vector3.Distance(path[i], path[i + 1]);
                if (s <= l || i + 2 == path.Length) {
                    Vector3 dir = (path[i + 1] - path[i]) / Mathf.Max(l, 1e-4f);
                    return (path[i] + dir * Mathf.Min(s, l), dir);
                }
                s -= l;
            }
            return (path[0], Vector3.down);
        }

        // A box round the ladder, along the line from its head to its foot and as deep as it bows out from it.
        internal static (Vector3 center, Vector3 size, Quaternion rotation) Bounds(Vector3[] path) {
            Vector3 head = path[0];
            Vector3 foot = path[path.Length - 1];
            Vector3 chord = foot - head;
            Vector3 dir = chord.magnitude > 1e-4f ? chord.normalized : Vector3.down;
            Vector3 n = Vector3.Cross(dir, Vector3.forward);
            float lo = path.Min(p => Vector3.Dot(p - head, n));
            float hi = path.Max(p => Vector3.Dot(p - head, n));
            Vector3 center = (head + foot) * 0.5f + n * ((lo + hi) * 0.5f);
            return (center, new Vector3(hi - lo + 0.15f, chord.magnitude + 0.1f, HalfWidth * 2f + 0.1f), Quaternion.LookRotation(Vector3.forward, -dir));
        }

        internal static Vector3 Nearest(IList<Vector3> path, Vector3 point) {
            Vector3 best = path[0];
            for (int i = 0; i + 1 < path.Count; i++) {
                Vector3 along = path[i + 1] - path[i];
                float t = Mathf.Clamp01(Vector3.Dot(point - path[i], along) / Mathf.Max(1e-4f, along.sqrMagnitude));
                Vector3 q = path[i] + along * t;
                if ((q - point).sqrMagnitude < (best - point).sqrMagnitude) {
                    best = q;
                }
            }
            return best;
        }

        internal static bool InReach(Vector3 player, IList<Vector3> path) {
            Vector3 chest = player + Vector3.up * 0.9f;
            return (Nearest(path, chest) - chest).magnitude <= Reach;
        }

        // As the game's own ladders do it: the player is put on the deck, facing inboard.
        internal static void Climb(Humanoid user, Vector3 deck, Vector3 facing) {
            user.transform.position = deck;
            user.transform.rotation = Quaternion.LookRotation(facing);
            user.SetLookDir(facing);
            Physics.SyncTransforms();
        }

        internal static string HoverText(bool reach) => reach
            ? "\n[<color=yellow><b>$KEY_Use</b></color>] $sb_climb"
            : "\n<color=#888888>$piece_toofar</color>";
    }
}
