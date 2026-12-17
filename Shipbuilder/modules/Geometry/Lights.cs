using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    internal enum MountKind : byte { Mast, Bow, Helm, Side }

    // A place a lantern or mist light hangs from. `Anchor` (x, z) is where the piece itself stands on the
    // slipway: on the centre line at the mast, bow or helm it hangs from, or on the top edge of a side.
    internal struct Mount {
        public MountKind Kind;
        public Vector2 Anchor;
        public float Side;
        // What a player looks at to hang a light here.
        public Vector3 Aim;
    }

    internal struct LightPoint {
        public Vector3 At;
        public bool Wisp;
        // The box round it that a player aims at to switch it.
        public Vector3 Size;
    }

    // Lanterns and mist lights hang from a bracket on the aft face of a mast, from an arm out over the bow's
    // stem, from a post beside the helm, or from posts along the top edge of either side. A light finds its
    // mount again from where it stands, so it follows its mast or side when the ship around it changes.
    internal static class Lights {
        private const float SideSpacing = 1f;
        private const float Grid = 0.25f;
        // How far a side's post must stand from where a shroud or brace comes down to it.
        private const float FootClearance = 0.3f;
        // How far from a mount's bracket a player may aim and still hang a light there.
        private const float AimReach = 2.5f;
        private const float HelmPostX = -0.62f, HelmPostZ = 0.45f;
        // A side's lights stand on its top edge; a piece nearer the centre line than this belongs to the mast,
        // bow or helm at its z, or to nothing.
        private const float SideX = 0.3f;

        internal static float Scale(TierShape shape) => 1f + 0.05f * shape.Level;

        private static IEnumerable<Mount> Fixed(ShipModel m) {
            foreach (PartRecord mast in m.Of(PartRole.Mast)) {
                yield return new Mount { Kind = MountKind.Mast, Anchor = new Vector2(0f, mast.Z), Aim = new Vector3(0f, MastBracketY(m, mast), mast.Z) };
            }
            if (m.Bow != null) {
                Ornaments.Post post = Ornaments.Of(m, true);
                yield return new Mount { Kind = MountKind.Bow, Anchor = new Vector2(0f, m.Bow.Z), Aim = new Vector3(0f, BowArmY(m, post), post.Foot.z) };
            }
            foreach (PartRecord helm in m.Of(PartRole.Helm)) {
                yield return new Mount { Kind = MountKind.Helm, Anchor = new Vector2(0f, helm.Z), Aim = new Vector3(HelmPostX, Helms.Seat(m, helm.Z) + 1.2f, helm.Z + HelmPostZ) };
            }
        }

        private static Mount? SideMount(ShipModel m, float side, float z) {
            if (z < m.KeelMin + 0.3f || z > m.KeelMax - 0.3f || m.Covered(PartRole.Hull, z - 0.05f, z + 0.05f) == false) {
                return null;
            }
            Vector2 top = Top(m, z);
            return new Mount { Kind = MountKind.Side, Side = side, Anchor = new Vector2(side * top.x, z), Aim = new Vector3(side * top.x, top.y, z) };
        }

        private static Vector2 Top(ShipModel m, float z) {
            Vector2[] outline = m.Outline(z);
            return outline[outline.Length - 1];
        }

        internal static Mount? MountOf(ShipModel m, PartRecord light) {
            if (m.HasKeel == false) {
                return null;
            }
            Vector2 at = new Vector2(light.X, light.Z);
            foreach (Mount mount in Fixed(m)) {
                if ((mount.Anchor - at).sqrMagnitude < 0.05f * 0.05f) {
                    return mount;
                }
            }
            return Mathf.Abs(light.X) >= SideX ? SideMount(m, Mathf.Sign(light.X), light.Z) : null;
        }

        // The free mount nearest `aim` (in the model's frame) that a light may hang from, or null with the
        // reason it cannot: one light to a mast, the bow or the helm, and a side's a metre apart.
        internal static Mount? Snap(ShipModel m, Vector3 aim, out string why) {
            why = null;
            if (m.Parts.Count >= ValConfig.MaxPartsPerShip.Value) {
                why = "$sb_msg_partcap";
                return null;
            }
            if (m.HasKeel == false) {
                why = "$sb_msg_needkeel";
                return null;
            }
            List<Mount> taken = m.Parts.Where(p => p.Def.IsLight).Select(p => MountOf(m, p)).Where(t => t != null).Select(t => t.Value).ToList();
            List<Mount> candidates = Fixed(m).Where(f => taken.Any(t => t.Kind == f.Kind && t.Anchor == f.Anchor) == false).ToList();
            List<float> feet = Masts.SideFeet(m);
            float near = Mathf.Round(aim.z / Grid) * Grid;
            foreach (float side in new[] { 1f, -1f }) {
                List<float> ladders = Ladders.On(m, side);
                List<(float z, float clear)> turrets = Turrets.On(m, side);
                for (float z = near - 3f; z <= near + 3f + 0.001f; z += Grid) {
                    if (taken.Any(t => t.Kind == MountKind.Side && t.Side == side && Mathf.Abs(t.Anchor.y - z) < SideSpacing - 0.01f)
                        || feet.Any(f => Mathf.Abs(f - z) < FootClearance) || ladders.Any(l => Mathf.Abs(l - z) < Ladders.LightClearance)
                        || turrets.Any(t => Mathf.Abs(t.z - z) < t.clear) || Oars.Near(m, z, Oars.LightClearance) || m.Open(side, z, 0.35f)) {
                        continue;
                    }
                    Mount? mount = SideMount(m, side, z);
                    if (mount != null) {
                        candidates.Add(mount.Value);
                    }
                }
            }
            if (candidates.Count == 0) {
                why = "$sb_msg_nomount";
                return null;
            }
            Mount best = candidates.OrderBy(c => (c.Aim - aim).sqrMagnitude).First();
            if ((best.Aim - aim).magnitude > AimReach) {
                why = "$sb_msg_nomount";
                return null;
            }
            return best;
        }

        // A mast's bracket stands above the heads of the crew walking aft of it, below where its sail can reach.
        private static float MastBracketY(ShipModel m, PartRecord mast) {
            MastSize size = Masts.Size(m, mast);
            return size.Floor + Mathf.Min(2.5f, size.Height * 0.4f);
        }

        // Under the tier's cap at the head of the bow's stem, and on the stem's upright rather than its curve.
        private static float BowArmY(ShipModel m, Ornaments.Post post) {
            return Mathf.Max(post.Foot.y - post.Skirt - 0.18f, HullMath.StemPoint(m, true, 1f).y + 0.1f);
        }

        internal static void Build(PartGeometry g, ShipModel m, PartRecord p) {
            float s = Scale(p.Shape);
            bool rope = Fittings.Roped(p.Shape);
            MatKind frame = rope ? MatKind.Dark : MatKind.Metal;
            Mount? mount = MountOf(m, p);
            Vector3 hang = mount == null ? Stand(g, p, s, frame) : Bracket(g, m, mount.Value, s, frame);
            bool wisp = p.Def.Role == PartRole.MistLight;
            Vector3 light = wisp ? Wisp(g, hang, s, rope ? MatKind.Rope : MatKind.Metal, frame) : Lantern(g, hang, s, rope ? MatKind.Rope : MatKind.Metal, frame);
            Vector3 size = new Vector3(0.35f, 0.5f, 0.35f) * s;
            g.Lights.Add(new LightPoint { At = light, Wisp = wisp, Size = size });
            // Only to aim at and take down on the slipway: a launched ship's lights are not in anyone's way.
            g.Box(light, size, Quaternion.identity, buildOnly: true);
        }

        // With nothing to hang from, as on land or in its icon, a light stands on a post of its own.
        private static Vector3 Stand(PartGeometry g, PartRecord p, float s, MatKind frame) {
            Vector3 foot = new Vector3(p.X, 0f, p.Z);
            float height = 1.3f * s;
            MeshData dark = g.Mesh(MatKind.Dark);
            dark.Beam(foot, foot + Vector3.up * 0.06f, Vector3.forward, 0.3f * s, 0.3f * s);
            dark.Beam(foot, foot + Vector3.up * height, Vector3.forward, 0.07f * s, 0.07f * s);
            Vector3 end = foot + new Vector3(0f, height - 0.04f * s, 0.35f * s);
            g.Mesh(frame).Beam(foot + Vector3.up * (height - 0.04f * s), end, Vector3.up, 0.04f * s, 0.04f * s);
            return end;
        }

        // Returns the end of the arm the light hangs from.
        private static Vector3 Bracket(PartGeometry g, ShipModel m, Mount mount, float s, MatKind frame) {
            MeshData dark = g.Mesh(MatKind.Dark);
            MeshData arms = g.Mesh(frame);
            float arm = 0.04f * s;
            switch (mount.Kind) {
                case MountKind.Mast: {
                    PartRecord mast = m.MastAt(mount.Anchor.y);
                    MastSize size = Masts.Size(m, mast);
                    float y = MastBracketY(m, mast);
                    // The band hugs the mast, which narrows from its foot to halfway up as Masts draws it.
                    float r = Mathf.Lerp(size.Radius, Mathf.Lerp(size.Radius, size.Top, 0.4f), (y - size.Floor + 0.3f) / (size.Height * 0.5f + 0.3f));
                    float z = mast.Z;
                    arms.Cylinder(new Vector3(0f, y - 0.05f * s, z), 0.1f * s, r + 0.015f, 8, 1f, capped: true);
                    Vector3 end = new Vector3(0f, y, z - r - 0.42f * s);
                    arms.Beam(new Vector3(0f, y, z - r), end, Vector3.up, arm, arm);
                    arms.Beam(new Vector3(0f, y - 0.28f * s, z - r), new Vector3(0f, y, z - r - 0.28f * s), Vector3.up, arm * 0.8f, arm * 0.8f);
                    return end - new Vector3(0f, arm * 0.5f, -0.03f * s);
                }
                case MountKind.Bow: {
                    Ornaments.Post post = Ornaments.Of(m, true);
                    float y = BowArmY(m, post);
                    float front = post.Foot.z + post.Stem * 0.5f;
                    arms.Cylinder(new Vector3(0f, y - 0.05f * s, post.Foot.z), 0.1f * s, post.Stem * 0.5f / Mathf.Cos(Mathf.PI / 8f) + 0.015f, 8, 1f, capped: true, phase: Mathf.PI / 8f);
                    Vector3 end = new Vector3(0f, y + 0.12f * s, front + 0.55f * s);
                    arms.Beam(new Vector3(0f, y, front - 0.02f), end, Vector3.up, arm * 1.2f, arm * 1.2f);
                    arms.Beam(new Vector3(0f, y - 0.3f * s, front - 0.02f), new Vector3(0f, y + 0.04f * s, front + 0.32f * s), Vector3.up, arm, arm);
                    return end - new Vector3(0f, arm * 0.6f, 0.03f * s);
                }
                case MountKind.Helm: {
                    PartRecord helm = m.Of(PartRole.Helm).First(h => Mathf.Abs(h.Z - mount.Anchor.y) < 0.05f);
                    // Standing on the helm's platform where it has one, as its tiller post does.
                    float seat = Helms.Seat(m, helm.Z);
                    Vector3 post = new Vector3(HelmPostX, seat + 2.05f, helm.Z + HelmPostZ);
                    dark.Beam(new Vector3(post.x, seat, post.z), post, Vector3.forward, 0.12f, 0.12f);
                    Vector3 end = post + new Vector3(0f, -0.04f * s, -0.4f * s);
                    arms.Beam(post - new Vector3(0f, 0.04f * s, 0f), end, Vector3.up, arm, arm);
                    arms.Beam(post - new Vector3(0f, 0.32f * s, 0f), end + new Vector3(0f, 0f, 0.14f * s), Vector3.up, arm * 0.8f, arm * 0.8f);
                    return end - new Vector3(0f, arm * 0.5f, -0.03f * s);
                }
                default: {
                    float z = mount.Anchor.y;
                    float side = mount.Side;
                    Vector2 top = Top(m, z);
                    float rail = m.RailAt(z) != null ? 0.1f : 0f;
                    float x = top.x - 0.03f;
                    float height = top.y + rail + 0.85f * s;
                    dark.Beam(new Vector3(side * x, top.y - 0.12f, z), new Vector3(side * x, height, z), Vector3.forward, 0.08f * s, 0.08f * s);
                    Vector3 end = new Vector3(side * (top.x + 0.38f * s), height - 0.04f * s, z);
                    arms.Beam(new Vector3(side * x, height - 0.04f * s, z), end, Vector3.up, arm, arm);
                    arms.Beam(new Vector3(side * x, height - 0.32f * s, z), new Vector3(side * (top.x + 0.22f * s), height - 0.05f * s, z), Vector3.up, arm * 0.8f, arm * 0.8f);
                    return end - new Vector3(side * 0.03f * s, arm * 0.5f, 0f);
                }
            }
        }

        // Returns where the flame burns.
        private static Vector3 Lantern(PartGeometry g, Vector3 hang, float s, MatKind hook, MatKind frame) {
            MeshData metal = g.Mesh(frame);
            Vector3 apex = hang - Vector3.up * 0.07f * s;
            g.Mesh(hook).Rod(hang + Vector3.up * 0.01f, apex, 0.012f * s, 5, 1f);
            float half = 0.12f * s;
            float capBase = apex.y - 0.07f * s;
            int a = metal.Add(apex, new Vector2(0.5f, 1f));
            Vector3[] corners = {
                new Vector3(-half, capBase, -half), new Vector3(half, capBase, -half), new Vector3(half, capBase, half), new Vector3(-half, capBase, half),
            };
            for (int i = 0; i < 4; i++) {
                Vector3 c0 = new Vector3(apex.x, 0f, apex.z) + corners[i];
                Vector3 c1 = new Vector3(apex.x, 0f, apex.z) + corners[(i + 1) % 4];
                int b = metal.Add(c0, new Vector2(0f, 0f));
                int c = metal.Add(c1, new Vector2(1f, 0f));
                metal.Tri(a, b, c, (c0 + c1) * 0.5f - new Vector3(apex.x, capBase - 0.2f * s, apex.z));
            }
            Vector3 axis = new Vector3(apex.x, 0f, apex.z);
            float glassTop = capBase - 0.025f * s;
            float glassBottom = glassTop - 0.22f * s;
            Plate(metal, axis + Vector3.up * (capBase - 0.0125f * s), half * 2f, 0.025f * s);
            Plate(metal, axis + Vector3.up * (glassBottom - 0.015f * s), half * 2f, 0.03f * s);
            float post = half - 0.02f * s;
            foreach (Vector2 c in new[] { new Vector2(post, post), new Vector2(-post, post), new Vector2(post, -post), new Vector2(-post, -post) }) {
                Vector3 at = axis + new Vector3(c.x, 0f, c.y);
                metal.Beam(at + Vector3.up * glassBottom, at + Vector3.up * glassTop, Vector3.forward, 0.022f * s, 0.022f * s, 1f);
            }
            g.Mesh(MatKind.Flame).Cylinder(axis + Vector3.up * (glassBottom + 0.02f * s), 0.18f * s, 0.075f * s, 6, 1f, capped: true);
            return axis + Vector3.up * (glassBottom + 0.11f * s);
        }

        // Returns the wisp's middle.
        private static Vector3 Wisp(PartGeometry g, Vector3 hang, float s, MatKind hook, MatKind frame) {
            MeshData metal = g.Mesh(frame);
            float radius = 0.14f * s;
            Vector3 cap = hang - Vector3.up * 0.06f * s;
            g.Mesh(hook).Rod(hang + Vector3.up * 0.01f, cap, 0.012f * s, 5, 1f);
            metal.Cylinder(cap - Vector3.up * 0.04f * s, 0.04f * s, 0.05f * s, 8, 1f, capped: true);
            Vector3 middle = cap - Vector3.up * (0.04f * s + radius);
            const int segments = 10;
            for (int hoop = 0; hoop < 3; hoop++) {
                Quaternion turn = Quaternion.Euler(0f, hoop * 60f, 0f);
                for (int i = 0; i < segments; i++) {
                    float a0 = i * Mathf.PI * 2f / segments;
                    float a1 = (i + 1) * Mathf.PI * 2f / segments;
                    Vector3 p0 = middle + turn * new Vector3(Mathf.Sin(a0), Mathf.Cos(a0), 0f) * radius;
                    Vector3 p1 = middle + turn * new Vector3(Mathf.Sin(a1), Mathf.Cos(a1), 0f) * radius;
                    metal.Rod(p0, p1, 0.01f * s, 4, 1f);
                }
            }
            metal.Cylinder(middle - Vector3.up * (radius + 0.03f * s), 0.035f * s, 0.035f * s, 8, 1f, capped: true);
            Sphere(g.Mesh(MatKind.Wisp), middle, 0.085f * s);
            return middle;
        }

        private static void Plate(MeshData mesh, Vector3 center, float size, float thickness) {
            mesh.Beam(center - Vector3.up * thickness * 0.5f, center + Vector3.up * thickness * 0.5f, Vector3.forward, size, size, 1f);
        }

        private static void Sphere(MeshData mesh, Vector3 center, float radius) {
            const int rings = 6, sides = 10;
            int[,] v = new int[rings + 1, sides + 1];
            for (int i = 0; i <= rings; i++) {
                float lat = Mathf.PI * i / rings;
                for (int j = 0; j <= sides; j++) {
                    float lon = Mathf.PI * 2f * j / sides;
                    Vector3 d = new Vector3(Mathf.Sin(lat) * Mathf.Cos(lon), Mathf.Cos(lat), Mathf.Sin(lat) * Mathf.Sin(lon));
                    v[i, j] = mesh.Add(center + d * radius, new Vector2(j / (float)sides, i / (float)rings));
                }
            }
            for (int i = 0; i < rings; i++) {
                for (int j = 0; j < sides; j++) {
                    Vector3 outward = mesh.Vertices[v[i, j]] + mesh.Vertices[v[i + 1, j + 1]] - 2f * center;
                    mesh.Quad(v[i, j], v[i, j + 1], v[i + 1, j + 1], v[i + 1, j], outward);
                }
            }
        }
    }
}
