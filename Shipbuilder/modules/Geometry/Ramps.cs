using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // A docking ramp as it stands raised, in the model's frame: leaves of one length folded flat against each other,
    // the first standing in for the ship's side and hinged along the floor's edge. A point on it is `s` along the
    // hinge towards the bow, `t` up from the hinge and `n` inboard of the first leaf's tread.
    internal struct RampSpot {
        public float Side;
        public Vector3 Hinge, Along, Up, In;
        public float Width, Leaf;
        public int Leaves;
        // How far the raised ramp must swing out to lie level, in degrees.
        public float Level;

        internal float Length => Leaf * Leaves;

        internal Vector3 At(float s, float t, float n) => Hinge + Along * s + Up * t + In * n;

        // The turn that lets the first leaf down by `degrees`, about the hinge.
        internal Quaternion Swing(float degrees) => Quaternion.AngleAxis(-Side * degrees, Along);

        // Where leaf `k` is hinged to the one before it: in turn at the raised ramp's top and at its foot.
        internal Vector3 Joint(int k) => k == 0 ? Hinge : At(0f, k % 2 == 1 ? Leaf : 0f, (k - 1) * Ramps.Thickness);

        // The turn of leaf `k` about that joint which unfolds it by `degrees`, 180 lying it end to end with the last.
        internal Quaternion Unfold(int k, float degrees) => Swing(k % 2 == 1 ? degrees : -degrees);
    }

    // A length of one side, from the floor up, that folds down to a dock for carts, animals and crew to walk aboard.
    internal static class Ramps {
        internal const float Thickness = 0.06f;
        // Finer than other pieces', as a ramp often only just fits between two shrouds.
        private const float Grid = 0.125f;
        private const float AimReach = 3f;
        private const float Post = 0.2f;
        // Room kept clear on deck inside the ramp.
        private const float Landing = 1.2f;
        private const float Lowest = 0.45f;
        // The most the deck may climb along a ramp. The hinge is level, so that the ramp lies flat on a dock, and the deck
        // stands that much above it at one end and below it at the other, shared between them.
        private const float MostClimb = 0.5f;

        // The narrowest leaves the game's cart, 1.65 m over its wheels, room to be steered through.
        internal static float Width(TierShape shape) => Mathf.Lerp(2.4f, 4f, Mathf.InverseLerp(1f, 7f, shape.Level));

        internal static float Sill(ShipModel m, float z0, float z1) => (m.FloorAt(z0) + m.FloorAt(z1)) * 0.5f;

        private static bool Steep(ShipModel m, float z0, float z1) => Mathf.Abs(m.FloorAt(z1) - m.FloorAt(z0)) > MostClimb;

        internal static RampSpot? SpotOf(ShipModel m, PartRecord ramp) {
            float side = Ladders.SideOf(ramp);
            return side == 0f || m.HasKeel == false ? null : Spot(m, ramp.Shape, side, ramp.Z);
        }

        private static RampSpot? Spot(ShipModel m, TierShape shape, float side, float z) {
            float width = Width(shape);
            float z0 = z - width * 0.5f, z1 = z + width * 0.5f;
            if (z0 < m.KeelMin + Post || z1 > m.KeelMax - Post || m.Covered(PartRole.Hull, z0 - Post, z1 + Post) == false || m.Covered(PartRole.Deck, z0, z1) == false || Steep(m, z0, z1)) {
                return null;
            }
            float sill = Sill(m, z0, z1);
            Vector3 Foot(float at) => new Vector3(side * (HullMath.WidthAt(m.Outline(at), sill) - PartBuilder.Skin - 0.02f), sill, at);
            Vector3 Head(float at) {
                Vector2[] ring = m.Outline(at);
                return new Vector3(side * (ring[ring.Length - 1].x - PartBuilder.Skin), ring[ring.Length - 1].y, at);
            }
            Vector3 hinge = (Foot(z0) + Foot(z1)) * 0.5f;
            Vector3 along = (Foot(z1) - Foot(z0)).normalized;
            Vector3 up = Vector3.ProjectOnPlane((Head(z0) + Head(z1)) * 0.5f - hinge, along).normalized;
            float leaf = Mathf.Min(Vector3.Dot(Head(z0) - hinge, up), Vector3.Dot(Head(z1) - hinge, up));
            if (leaf < Lowest) {
                return null;
            }
            return new RampSpot {
                Side = side, Hinge = hinge, Along = along, Up = up, In = Vector3.Cross(up, along) * -side, Width = width, Leaf = leaf,
                Leaves = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(2.8f, 5f, shape.Level / 7f) / leaf), 2, 3),
                Level = Vector3.Angle(up, Vector3.ProjectOnPlane(Vector3.right * side, along)),
            };
        }

        // Where a ramp nearest `aim` (in the model's frame) may open the side: one to a side, clear of everything that
        // meets the side there and of what stands on the deck inside it. Null, with the reason, when nowhere is.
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
            float side = aim.x >= 0f ? 1f : -1f;
            if (m.Openings.Any(o => o.side == side)) {
                why = "$sb_msg_rampside";
                return null;
            }
            float half = Width(def.Shape) * 0.5f;
            List<float> feet = Masts.SideFeet(m);
            List<float> ladders = Ladders.On(m, side);
            List<float> lights = Ladders.SideLights(m, side);
            List<(float z, float clear)> turrets = Turrets.On(m, side);
            float near = Mathf.Round(aim.z / Grid) * Grid;
            for (int i = 0; i <= Mathf.RoundToInt(AimReach / Grid); i++) {
                foreach (float z in new[] { near + i * Grid, near - i * Grid }) {
                    if (Spot(m, def.Shape, side, z) is RampSpot && feet.All(f => Mathf.Abs(f - z) >= half + 0.15f) && ladders.All(l => Mathf.Abs(l - z) >= half + 0.45f)
                        && lights.All(l => Mathf.Abs(l - z) >= half + 0.35f) && turrets.All(t => Mathf.Abs(t.z - z) >= half + t.clear + 0.1f)
                        && Oars.Near(m, z, half + Oars.RampClearance) == false && LandingClear(m, side, z, half)) {
                        return new Vector2(side * PartBuilder.SideTop(m, z).top.x, z);
                    }
                }
            }
            why = Steep(m, near - half, near + half) ? "$sb_msg_rampsteep" : "$sb_msg_noramproom";
            return null;
        }

        private static bool LandingClear(ShipModel m, float side, float z, float half) {
            float inner = HullMath.WidthAt(m.Outline(z), m.FloorAt(z)) - Landing;
            return m.Parts.Where(p => p.Def.OnDeck).All(p => Mathf.Abs(p.Z - z) >= half + Stowage.Reach(p.Def) || side * p.X + Stowage.Reach(p.Def) <= inner)
                && m.Of(PartRole.Catapult).All(c => Mathf.Abs(c.Z - z) >= half + Catapults.Radius(c.Shape) || Catapults.Radius(c.Shape) <= inner)
                && m.Of(PartRole.Helm).All(h => {
                    (float zMin, float zMax, float halfWidth) = Helms.Footprint(m, h);
                    return z + half <= zMin || z - half >= zMax || halfWidth <= inner;
                });
        }

        // Whether something reaching `r` around (x, z) on the deck stands where a ramp lands its passengers.
        internal static bool Lands(ShipModel m, float x, float z, float r) =>
            m.Openings.Any(o => z > o.z0 - r && z < o.z1 + r && o.side * x + r > HullMath.WidthAt(m.Outline(z), m.FloorAt(z)) - Landing);

        // Whether a mast or sail put on this ship would bring its rigging down in a ramp's way.
        internal static bool Fouls(ShipModel m, PartDef def, float z) {
            if (m.Openings.Count == 0) {
                return false;
            }
            ShipModel rigged = new ShipModel(m.Parts.Append(new PartRecord { Def = def, Shape = def.Shape, Z = z }));
            return Masts.SideFeet(rigged).Any(f => rigged.Open(1f, f, 0.15f) || rigged.Open(-1f, f, 0.15f));
        }

        internal static void Build(PartGeometry g, ShipModel m, PartRecord p) {
            if (!(SpotOf(m, p) is RampSpot spot)) {
                Stowed(g, p);
                return;
            }
            g.Ramp = spot;
            float z0 = p.Z - spot.Width * 0.5f, z1 = p.Z + spot.Width * 0.5f;
            List<float> zs = m.Cut(Enumerable.Range(0, 9).Select(i => Mathf.Lerp(z0, z1, i / 8f)).ToList());
            List<Vector2[]> rings = zs.Select(z => PartBuilder.Cut(m.Outline(z), spot.Hinge.y, true)).ToList();

            // Posts either side of the opening, over the planks' cut ends, and the sill the ramp is hinged to.
            MeshData dark = g.Mesh(MatKind.Dark);
            float size = PartBuilder.FrameSize(m);
            foreach ((float z, float dir) in new[] { (z0, -1f), (z1, 1f) }) {
                PartBuilder.Frame(dark, spot.Side, m.Outline(z + dir * size * 0.6f), z + dir * size * 0.6f, m.FloorAt(z), size);
                CutEnd(dark, spot, PartBuilder.Cut(m.Outline(z), spot.Hinge.y, true), z, -dir, inside: PartBuilder.Skin);
            }
            dark.Beam(spot.At(-spot.Width * 0.5f, -0.05f, 0.06f), spot.At(spot.Width * 0.5f, -0.05f, 0.06f), Vector3.up, 0.14f, 0.08f);
            // Where the deck stands higher than the sill, a board closes the gap under it.
            for (int j = 1; j < zs.Count; j++) {
                Vector3 Edge(float z, float y) => new Vector3(spot.At((z - spot.Hinge.z) / spot.Along.z, 0f, 0.01f).x, y, z);
                float a = m.FloorAt(zs[j - 1]), b = m.FloorAt(zs[j]), low = spot.Hinge.y - 0.04f;
                if (Mathf.Max(a, b) > spot.Hinge.y) {
                    dark.Quad(dark.Add(Edge(zs[j - 1], low), new Vector2(zs[j - 1], 0f)), dark.Add(Edge(zs[j], low), new Vector2(zs[j], 0f)),
                        dark.Add(Edge(zs[j], Mathf.Max(b, low)), new Vector2(zs[j], 0.2f)), dark.Add(Edge(zs[j - 1], Mathf.Max(a, low)), new Vector2(zs[j - 1], 0.2f)), Vector3.right * spot.Side);
                }
            }

            for (int k = 0; k < spot.Leaves; k++) {
                g.Leaves.Add(new PartGeometry { Wood = g.Wood, Metal = g.Metal, Sail = g.Sail, Level = g.Level });
            }
            Door(g.Leaves[0], m, spot, zs, rings);
            for (int k = 1; k < spot.Leaves; k++) {
                Leaf(g.Leaves[k], spot, k);
            }
            g.Box(spot.At(0f, spot.Leaf * 0.5f, 0f), LeafSize(spot, 0.16f), LeafTurn(spot), buildOnly: true);
        }

        // With no planked, decked side to open, as when the hull beside it is taken down, two leaves lie stacked on the
        // slipway where it stood, so it can still be seen and taken down.
        private static void Stowed(PartGeometry g, PartRecord p) {
            const float leaf = 1.1f;
            float width = Width(p.Shape);
            MeshData wood = g.Mesh(MatKind.Wood);
            MeshData dark = g.Mesh(MatKind.Dark);
            for (int k = 0; k < 2; k++) {
                float top = 0.12f * (k + 1);
                PartBuilder.Boards(wood, p.Z - width * 0.5f, p.Z + width * 0.5f, new PartBuilder.Row(p.X - leaf * 0.5f, p.X + leaf * 0.5f, top));
                foreach (float s in new[] { -0.4f, 0f, 0.4f }) {
                    dark.Beam(new Vector3(p.X - leaf * 0.5f, top - 0.09f, p.Z + s * width), new Vector3(p.X + leaf * 0.5f, top - 0.09f, p.Z + s * width), Vector3.up, 0.1f, 0.06f);
                }
            }
            g.Box(new Vector3(p.X, 0.12f, p.Z), new Vector3(leaf, 0.24f, width), Quaternion.identity);
        }

        internal static Quaternion LeafTurn(RampSpot spot) => Quaternion.LookRotation(spot.Along, spot.Up);

        internal static Vector3 LeafSize(RampSpot spot, float thickness) => new Vector3(thickness, spot.Leaf, spot.Width);

        // Leaf `k`'s own depth through the folded ramp: its tread and its underside.
        internal static (float tread, float under) Depths(int k) =>
            k == 0 ? (0f, -Thickness) : k % 2 == 1 ? ((k - 1) * Thickness, k * Thickness) : (k * Thickness, (k - 1) * Thickness);

        // The end grain of a side cut through at z, between its outer face and either its inner one or the ramp's tread.
        private static void CutEnd(MeshData mesh, RampSpot spot, Vector2[] ring, float z, float facing, float inside = 0f) {
            int outer = -1, inner = -1;
            for (int i = 0; i < ring.Length; i++) {
                if (i > 0 && (ring[i] - ring[i - 1]).sqrMagnitude < 1e-6f) {
                    continue;
                }
                Vector2 normal = PartBuilder.Outward(ring, i);
                Vector3 a = new Vector3(spot.Side * (ring[i].x + normal.x * 0.01f), ring[i].y + normal.y * 0.01f, z);
                Vector3 b = inside > 0f ? new Vector3(spot.Side * (ring[i].x - normal.x * inside), ring[i].y - normal.y * inside, z) : a - spot.In * Vector3.Dot(a - spot.Hinge, spot.In);
                int nextOuter = mesh.Add(a, new Vector2(0f, ring[i].y * 0.5f)), nextInner = mesh.Add(b, new Vector2(0.05f, ring[i].y * 0.5f));
                if (outer >= 0) {
                    mesh.Quad(outer, inner, nextInner, nextOuter, Vector3.forward * facing);
                }
                (outer, inner) = (nextOuter, nextInner);
            }
        }

        // The first leaf: the side's own planks and trim outside, strapped with metal, and a tread inside.
        private static void Door(PartGeometry g, ShipModel m, RampSpot spot, List<float> zs, List<Vector2[]> rings) {
            // Plated where the hull beside it is.
            PartRecord hull = m.Of(PartRole.Hull).FirstOrDefault(h => spot.Hinge.z >= h.ZMin && spot.Hinge.z <= h.ZMax);
            PartBuilder.Planking(g.Mesh(hull == null ? MatKind.Wood : PartBuilder.Planks(hull)), g.Mesh(MatKind.Wood), spot.Side, zs, rings, PartBuilder.PlankEdges(m, true, m.StrakeAt((zs[0] + zs[zs.Count - 1]) * 0.5f) > 0.01f), 0, true);
            PartBuilder.GunwaleCap(g, m, spot.Side, zs, rings, flush: true);
            CutEnd(g.Mesh(MatKind.Dark), spot, rings[0], zs[0], -1f);
            CutEnd(g.Mesh(MatKind.Dark), spot, rings[zs.Count - 1], zs[zs.Count - 1], 1f);
            Tread(g, spot, 0, 0f);
            MeshData metal = g.Mesh(Fittings.Roped(TierShape.Current(Mathf.Max(0, g.Level))) ? MatKind.Dark : MatKind.Metal);
            foreach (int j in new[] { 1, zs.Count - 2 }) {
                for (int i = 1; i < rings[j].Length; i++) {
                    Vector2 a = rings[j][i - 1], b = rings[j][i];
                    if ((b - a).sqrMagnitude > 1e-6f) {
                        Vector2 na = PartBuilder.Outward(rings[j], i - 1) * 0.04f, nb = PartBuilder.Outward(rings[j], i) * 0.04f;
                        metal.Beam(new Vector3(spot.Side * (a.x + na.x), a.y + na.y, zs[j]), new Vector3(spot.Side * (b.x + nb.x), b.y + nb.y, zs[j]), Vector3.forward, 0.02f, 0.11f);
                    }
                }
            }
            foreach (float s in new[] { -0.36f, 0f, 0.36f }) {
                metal.Rod(spot.At(s * spot.Width - 0.12f, 0f, -0.03f), spot.At(s * spot.Width + 0.12f, 0f, -0.03f), 0.035f, 8);
            }
        }

        // A leaf folded inside the first, narrower than the last so that it clears the posts.
        private static void Leaf(PartGeometry g, RampSpot spot, int k) {
            Tread(g, spot, k, 0.03f * k);
            (float tread, float under) = Depths(k);
            MeshData dark = g.Mesh(MatKind.Dark);
            MeshData metal = g.Mesh(Fittings.Roped(TierShape.Current(Mathf.Max(0, g.Level))) ? MatKind.Dark : MatKind.Metal);
            float half = spot.Width * 0.5f - 0.03f * k;
            if (k < spot.Leaves - 1) {
                return;
            }
            // Its free end, which comes down on the dock, is shod.
            float end = k % 2 == 1 ? 0.04f : spot.Leaf - 0.04f;
            metal.Beam(spot.At(-half, end, (tread + under) * 0.5f), spot.At(half, end, (tread + under) * 0.5f), spot.Up, Thickness + 0.02f, 0.05f);
            // Battens on an underside that faces the deck while the ramp is up.
            if (k % 2 == 1) {
                float face = under + 0.015f;
                foreach (float s in new[] { -0.3f, 0.3f }) {
                    dark.Beam(spot.At(s * spot.Width, 0.08f, face), spot.At(s * spot.Width, spot.Leaf - 0.08f, face), spot.Along, 0.03f, 0.14f);
                }
            }
        }

        // A leaf's boards, laid along the ship, with cleats across the way up it.
        private static void Tread(PartGeometry g, RampSpot spot, int k, float narrower) {
            (float tread, float under) = Depths(k);
            MeshData wood = g.Mesh(MatKind.Wood);
            float half = spot.Width * 0.5f - narrower;
            float t0 = k == 0 ? 0f : 0.03f, t1 = spot.Leaf - (k == 0 ? 0f : 0.03f);
            int boards = Mathf.Max(2, Mathf.RoundToInt((t1 - t0) / 0.24f));
            for (int b = 0; b < boards; b++) {
                float a = Mathf.Lerp(t0, t1, b / (float)boards) + 0.004f, c = Mathf.Lerp(t0, t1, (b + 1) / (float)boards) - 0.004f;
                float shift = (b * 0.37f + k * 0.61f) % 1f * 2f;
                int[] v = new int[4];
                foreach ((float n, Vector3 facing) in new[] { (tread, spot.In * Mathf.Sign(tread - under)), (under, spot.In * Mathf.Sign(under - tread)) }) {
                    v[0] = wood.Add(spot.At(-half, a, n), PartBuilder.StripUv(PartBuilder.DeckStrip, shift, 0f));
                    v[1] = wood.Add(spot.At(half, a, n), PartBuilder.StripUv(PartBuilder.DeckStrip, shift + half * 2f, 0f));
                    v[2] = wood.Add(spot.At(half, c, n), PartBuilder.StripUv(PartBuilder.DeckStrip, shift + half * 2f, 1f));
                    v[3] = wood.Add(spot.At(-half, c, n), PartBuilder.StripUv(PartBuilder.DeckStrip, shift, 1f));
                    wood.Quad(v[0], v[1], v[2], v[3], facing);
                }
            }
            MeshData dark = g.Mesh(MatKind.Dark);
            float mid = (tread + under) * 0.5f;
            foreach (float s in new[] { -half, half }) {
                dark.Beam(spot.At(s, t0, mid), spot.At(s, t1, mid), spot.In, 0.05f, Thickness + 0.004f);
            }
            foreach (float t in new[] { t0, t1 }) {
                dark.Beam(spot.At(-half, t, mid), spot.At(half, t, mid), spot.In, 0.03f, Thickness);
            }
            int cleats = Mathf.Max(1, Mathf.FloorToInt((t1 - t0) / 0.42f));
            for (int i = 0; i < cleats; i++) {
                float t = Mathf.Lerp(t0, t1, (i + 0.5f) / cleats);
                float n = tread + Mathf.Sign(tread - under) * 0.008f;
                dark.Beam(spot.At(-half + 0.08f, t, n), spot.At(half - 0.08f, t, n), spot.In, 0.06f, 0.016f);
            }
        }
    }
}
