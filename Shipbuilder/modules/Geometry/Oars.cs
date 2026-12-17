using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // One oar, in the model's frame, and the seat its rower sits on facing aft.
    internal struct OarSpot {
        // Where the oar turns, on the side's top edge.
        public Vector3 Pivot;
        public float Side;
        // How far it reaches either way from there.
        public float Outboard, Inboard;
        // How far below level it points, in degrees, with its blade in the water and held clear of it.
        public float Dipped, Clear;
        // How far aft of straight out it trails at rest, in degrees.
        public float Trail;
        // The middle of the seat's top.
        public Vector3 Seat;
        public int Level;

        // Which way the oar points `aft` degrees aft of straight out from the side and `down` degrees below level.
        internal Quaternion Turn(float aft, float down) {
            float a = aft * Mathf.Deg2Rad, d = down * Mathf.Deg2Rad;
            return Quaternion.LookRotation(new Vector3(Side * Mathf.Cos(a) * Mathf.Cos(d), -Mathf.Sin(d), -Mathf.Sin(a) * Mathf.Cos(d)));
        }
    }

    // A pair of rowing benches, one at each side, each with an oar over the side's top edge. The rowers sit high enough
    // to work their oars over it, their feet on a board: on the deck, or on the ledge that runs along a tall side.
    internal static class Oars {
        // The room a rower needs along the ship, and how much of it the bench takes.
        internal const float Spacing = 1.2f;
        private const float BenchDepth = 0.32f;
        // The rower sits this far forward of the oar, whose handle is in front of them as they face aft.
        private const float SeatAhead = 0.42f;
        private const float Grid = 0.25f;
        private const float AimReach = 3f;
        private const float OverEdge = 0.09f;
        // A seated rower's hands are this far above the bench, and their feet this far below it.
        private const float Hands = 0.6f, Legs = 0.5f;
        // The highest a bench stands over the deck, and over the ledge, whose rowers would sit above the side's edge.
        private const float Tallest = 1.2f, TallestOnLedge = 1f;
        internal const float LadderClearance = 0.5f, LightClearance = 0.35f, RampClearance = 0.65f;
        private static readonly float[] Sides = { 1f, -1f };

        // Whether something this far either side of z along a side would be in an oar's way.
        internal static bool Near(ShipModel m, float z, float clear) => m.Of(PartRole.Oars).Any(o => Mathf.Abs(o.Z - z) < clear);

        // The share of a full crew this many pairs is: one to every rower and a half's room along the keel.
        internal static float Crew(ShipModel m) =>
            m.HasKeel == false ? 0f : Mathf.Clamp01(m.Count(PartRole.Oars) * Spacing * 1.5f / Mathf.Max(1f, m.KeelMax - m.KeelMin));

        internal static List<OarSpot> Of(ShipModel m, PartRecord p) {
            if (m.HasKeel == false || Holds(m, p.Z) == false) {
                return new List<OarSpot>();
            }
            return Sides.Select(side => Spot(m, p.Shape, side, p.Z)).ToList();
        }

        private static bool Holds(ShipModel m, float z) => z >= m.KeelMin + 0.2f && z + SeatAhead + BenchDepth * 0.5f <= m.KeelMax - 0.1f
            && m.Covered(PartRole.Hull, z - 0.2f, z + 0.6f)
            && m.DeckCovers(z) && m.DeckCovers(z + SeatAhead);

        private static OarSpot Spot(ShipModel m, TierShape shape, float side, float z) {
            (Vector2 top, _, _, float wale, float edge) = PartBuilder.SideTop(m, z);
            float over = edge + OverEdge - ShipStats.DraftOf(m.DepthAt(m.Mid));
            float outboard = Mathf.Clamp(1.8f + 1.5f * over, 2.3f, 9f);
            float dipped = Mathf.Asin(Mathf.Clamp((over + 0.28f) / outboard, 0f, 0.8f));
            float seatZ = z + SeatAhead;
            float ledge = m.LedgeAt(seatZ);
            float foot = m.FloorAt(seatZ) + ledge;
            float seatY = foot + Mathf.Clamp(edge + OverEdge + 0.75f * Mathf.Sin(dipped) - foot - Hands, 0.32f, ledge > 0f ? TallestOnLedge : Tallest);
            (float inner, float outer) = Bench(m, seatZ, seatY);
            // Aft along the side from here, how far the side turns out into the oar's way.
            float back = PartBuilder.SideTop(m, z - outboard * 0.5f).top.x;
            return new OarSpot {
                Pivot = new Vector3(side * top.x, edge + OverEdge, z), Side = side, Outboard = outboard, Level = shape.Level,
                Inboard = Mathf.Clamp((top.x - (inner + outer) * 0.5f) / Mathf.Cos(dipped) + 0.1f, 0.45f, 1.1f),
                Dipped = dipped * Mathf.Rad2Deg,
                Clear = Mathf.Asin(Mathf.Clamp((over - 0.45f) / outboard, -0.1f, 0.6f)) * Mathf.Rad2Deg,
                // Aft along the side, so more of it lies along the ship than stands out from it.
                Trail = 74f - Mathf.Max(0f, Mathf.Atan2(back + wale - top.x, outboard * 0.5f) * Mathf.Rad2Deg),
                Seat = new Vector3(side * (inner + outer) * 0.5f, seatY, seatZ),
            };
        }

        // How far out from the centre line the bench at z begins and ends.
        private static (float inner, float outer) Bench(ShipModel m, float z, float y) {
            float outer = HullMath.WidthAt(m.Outline(z), y) - 0.03f;
            return (m.LedgeAt(z) > 0f ? m.LedgeFront(z) + 0.02f : Mathf.Max(outer - 0.95f, 0.35f), outer);
        }

        // The boxes the benches of a pair at z take up on the deck, or none where they stand on a ledge over it.
        internal static bool Over(ShipModel m, PartRecord oars, float x, float z, float r) {
            if (m.LedgeAt(oars.Z + SeatAhead) > 0f) {
                return false;
            }
            float floor = m.FloorAt(oars.Z + SeatAhead);
            return Mathf.Abs(z - oars.Z - SeatAhead) < BenchDepth * 0.5f + r && Mathf.Abs(x) + r > Bench(m, oars.Z + SeatAhead, floor + 0.5f).inner;
        }

        // Where along the keel a pair nearest `raw` may go: clear of the other benches, of where rigging, ladders, side
        // lights, turrets and ramps meet the side, and of what stands on the deck. Null, with the reason, when nowhere is.
        internal static float? Snap(ShipModel m, float raw, out string why) {
            why = null;
            List<float> feet = Masts.SideFeet(m);
            List<PartRecord> others = m.Of(PartRole.Oars).ToList();
            bool Free(float z) {
                PartRecord here = new PartRecord { Z = z };
                return Holds(m, z) && others.All(o => Mathf.Abs(o.Z - z) > Spacing - 0.01f)
                    && feet.All(f => Mathf.Abs(f - z) > 0.2f)
                    && Sides.All(side => Ladders.On(m, side).All(l => Mathf.Abs(l - z) >= LadderClearance) && Ladders.SideLights(m, side).All(l => Mathf.Abs(l - z) >= LightClearance)
                        && m.Open(side, z, RampClearance) == false && Turrets.On(m, side).All(t => Mathf.Abs(t.z - z) >= t.clear + 0.1f))
                    && m.Parts.Where(p => p.Def.OnDeck).All(p => Over(m, here, p.X, p.Z, Stowage.Reach(p.Def)) == false)
                    && m.Of(PartRole.Catapult).All(c => Mathf.Abs(c.Z - z) > Catapults.Radius(c.Shape) + 0.3f)
                    && m.Of(PartRole.Helm).All(h => {
                        (float zMin, float zMax, float halfWidth) = Helms.Footprint(m, h);
                        return z + SeatAhead < zMin - 0.2f || z + SeatAhead > zMax + 0.2f || Over(m, here, halfWidth, z + SeatAhead, 0.05f) == false;
                    });
            }
            float near = Mathf.Round(raw / Grid) * Grid;
            for (int i = 0; i <= Mathf.RoundToInt(AimReach / Grid); i++) {
                foreach (float z in new[] { near + i * Grid, near - i * Grid }) {
                    if (Free(z)) {
                        return z;
                    }
                }
            }
            why = "$sb_msg_nooarroom";
            return null;
        }

        internal static void Build(PartGeometry g, ShipModel m, PartRecord p) {
            MeshData wood = g.Mesh(MatKind.Wood);
            MeshData dark = g.Mesh(MatKind.Dark);
            MeshData fitting = g.Mesh(Fittings.Roped(p.Shape) ? MatKind.Rope : MatKind.Metal);
            List<OarSpot> spots = Of(m, p);
            if (spots.Count == 0) {
                Stowed(g, wood, dark, p.Z);
                return;
            }
            foreach (OarSpot spot in spots) {
                g.Oars.Add(spot);
                float s = spot.Side;
                float z = spot.Seat.z;
                float top = spot.Seat.y;
                float foot = m.FloorAt(z) + m.LedgeAt(z);
                (float inner, float outer) = Bench(m, z, top);
                PartBuilder.Board(wood, new Vector3(s * inner, top - 0.03f, z), new Vector3(s * outer, top - 0.03f, z), BenchDepth, 0.06f);
                dark.Beam(new Vector3(s * (inner + 0.1f), foot - 0.02f, z), new Vector3(s * (inner + 0.1f), top - 0.05f, z), Vector3.forward, 0.09f, BenchDepth - 0.06f);
                dark.Beam(new Vector3(s * (inner + 0.1f), top - 0.11f, z), new Vector3(s * outer, top - 0.11f, z), Vector3.up, 0.08f, 0.1f);
                // A board for the rower's feet, on a leg where it stands well off the deck.
                float rest = Mathf.Max(foot + 0.09f, top - Legs);
                float far = HullMath.WidthAt(m.Outline(z - 0.5f), rest) - 0.03f;
                PartBuilder.Board(wood, new Vector3(s * (inner + 0.05f), rest, z - 0.5f), new Vector3(s * far, rest, z - 0.5f), 0.26f, 0.05f);
                if (rest > foot + 0.2f) {
                    dark.Beam(new Vector3(s * (inner + 0.14f), foot - 0.02f, z - 0.5f), new Vector3(s * (inner + 0.14f), rest - 0.02f, z - 0.5f), Vector3.forward, 0.08f, 0.16f);
                    dark.Beam(new Vector3(s * (inner + 0.14f), rest - 0.07f, z - 0.5f), new Vector3(s * (inner + 0.14f), rest - 0.07f, z - BenchDepth * 0.4f), Vector3.up, 0.07f, 0.08f);
                }
                g.Box(new Vector3(s * (inner + outer) * 0.5f, (foot + top) * 0.5f, z), new Vector3(outer - inner, top - foot, BenchDepth), Quaternion.identity);

                Vector3 at = spot.Pivot;
                dark.Beam(new Vector3(at.x, at.y - OverEdge + 0.02f, at.z - 0.26f), new Vector3(at.x, at.y - OverEdge + 0.02f, at.z + 0.26f), Vector3.up, 0.13f, 0.08f);
                foreach (float dz in new[] { -0.075f, 0.075f }) {
                    dark.Cylinder(at + new Vector3(0f, -0.06f, dz), 0.2f, 0.02f, 6, 1f, capped: true);
                }
                fitting.Cylinder(at + new Vector3(0f, -0.035f, 0f), 0.07f, 0.1f, 8, 1f);
            }
        }

        // With no planked, decked side to stand at, as when the hull under it is taken down, the pair stands on the
        // slipway as one bench with both oars laid on it, so it can still be seen and taken down.
        private static void Stowed(PartGeometry g, MeshData wood, MeshData dark, float z) {
            const float half = 0.7f, seat = 0.45f, oar = 1.5f;
            PartBuilder.Board(wood, new Vector3(-half, seat - 0.03f, z), new Vector3(half, seat - 0.03f, z), BenchDepth, 0.06f);
            foreach (float s in Sides) {
                dark.Beam(new Vector3(s * (half - 0.12f), 0f, z), new Vector3(s * (half - 0.12f), seat - 0.06f, z), Vector3.forward, 0.09f, BenchDepth - 0.06f);
                Vector3 handle = new Vector3(s * 0.25f, seat + 0.03f, z + oar);
                Vector3 neck = new Vector3(s * 0.25f, seat + 0.03f, z - oar + 0.7f);
                dark.Rod(handle, neck, 0.035f, 7, 1f);
                dark.Beam(neck, neck - Vector3.forward * 0.7f, Vector3.up, 0.18f, 0.03f);
            }
            g.Box(new Vector3(0f, (seat + 0.08f) * 0.5f, z), new Vector3(half * 2f, seat + 0.08f, oar * 2f), Quaternion.identity);
        }

        private static readonly Dictionary<(int, int), Mesh> shared = new Dictionary<(int, int), Mesh>();

        // An oar's mesh for a piece on a slipway, kept for every other of its size.
        internal static Mesh Shared(OarSpot spot) {
            (int, int) size = (Mathf.RoundToInt(spot.Outboard * 10f), Mathf.RoundToInt(spot.Inboard * 10f));
            if (shared.TryGetValue(size, out Mesh mesh) == false || mesh == null) {
                shared[size] = mesh = Oar(spot).ToMesh("sb_oar");
            }
            return mesh;
        }

        // An oar from its handle to its blade's tip, along z from where it turns.
        internal static MeshData Oar(OarSpot spot) {
            MeshData mesh = new MeshData();
            float blade = Mathf.Clamp(spot.Outboard * 0.28f, 0.7f, 1.4f);
            float wide = 0.085f + 0.006f * spot.Outboard;
            mesh.Rod(new Vector3(0f, 0f, -spot.Inboard), new Vector3(0f, 0f, 0.35f - spot.Inboard), 0.021f, 6);
            mesh.Rod(new Vector3(0f, 0f, 0.35f - spot.Inboard), new Vector3(0f, 0f, spot.Outboard - blade), 0.038f, 7, 0.5f, 0.028f);
            List<Vector2> outline = new List<Vector2> {
                new Vector2(spot.Outboard - blade, -0.028f), new Vector2(spot.Outboard - blade * 0.62f, -wide), new Vector2(spot.Outboard - 0.06f, -wide * 1.1f), new Vector2(spot.Outboard, -wide * 0.8f),
                new Vector2(spot.Outboard, wide * 0.8f), new Vector2(spot.Outboard - 0.06f, wide * 1.1f), new Vector2(spot.Outboard - blade * 0.62f, wide), new Vector2(spot.Outboard - blade, 0.028f),
            };
            mesh.Panel(outline, -0.014f, 0.014f, Vector2.right);
            return mesh;
        }
    }
}
