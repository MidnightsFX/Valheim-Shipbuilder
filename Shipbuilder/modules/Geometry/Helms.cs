using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // The helm: a bench and tiller, on the deck or on a platform high enough to see over the hull from, with stairs
    // down from it.
    internal static class Helms {
        // Valheim does not stop the camera at a ship's walls. A seated helmsman's camera follows a few metres
        // behind them, about this far above their seat and level with their eyes when they look at the horizon,
        // so a helm sunk between tall sides looks out through the stern.
        private const float EyeAboveSeat = 1.8f, SightClearance = 0.3f;
        private const float MinPlatform = 0.15f, Back = -0.9f, Front = 0.6f, HalfWidth = 0.85f;
        private const float StairRise = 0.25f, StairRun = 0.35f, StairHalfWidth = 0.55f;
        // The boards at the sides of the stairs, whose inner faces the steps are let into.
        private const float StringerWidth = 0.08f, StringerOver = 0.05f, StringerUnder = 0.1f;
        private const float RailHeight = 0.85f, RailedFrom = 0.7f;

        // A flight of stairs along the ship. The deck falls away from the helm towards the waist, so it is the deck at
        // the flight's foot, not under the helm, that sets its steps.
        private struct Flight {
            // How far to the side it comes down, past a mast that stands in its way.
            public float X;
            public float Z, Top, Rise;
            public int Steps;

            public float End => Z + StairRun * Steps;

            // The line through the front edges of the platform and every step.
            public float Nosing(float z) => Top - (z - Z) * Rise / StairRun;
        }

        private static Flight StairsFrom(ShipModel model, float z, float top) {
            int steps = 1;
            while (top - model.FloorAt(z + StairRun * (steps - 1)) > StairRise * steps) {
                steps++;
            }
            Flight flight = new Flight { Z = z, Top = top, Steps = steps, Rise = (top - model.FloorAt(z + StairRun * (steps - 1))) / steps };
            foreach (PartRecord mast in model.Of(PartRole.Mast)) {
                float radius = Masts.Size(model, mast).Radius;
                // To port: the tiller is in the way to starboard.
                float aside = radius + StairHalfWidth + StringerWidth + 0.05f;
                if (mast.Z > z - radius && mast.Z < flight.End + radius
                    && aside + StairHalfWidth + StringerWidth < Mathf.Min(HullMath.WidthAt(model.Outline(z + Back - Front), top), HullMath.WidthAt(model.Outline(flight.End), model.FloorAt(flight.End))) - 0.2f) {
                    flight.X = -aside;
                }
            }
            return flight;
        }

        // How far the platform reaches to port: out to its stairs.
        private static float Port(Flight flight) => Mathf.Min(-HalfWidth, flight.X - StairHalfWidth - StringerWidth);

        // Where the seated helmsman's feet are: on the floor, or as high above it as the camera needs to look
        // over the whole hull behind them rather than into it, as it may be zoomed out past the stern. Posts and
        // carving narrower than a metre are let through.
        internal static float Seat(ShipModel model, float z) {
            float sight = float.MinValue;
            // Fine steps: near the stern's tip its top edge climbs steeply just before it narrows past a metre.
            for (float d = 0.5f; ; d += 0.05f) {
                float at = z - d;
                Vector2 edge;
                if (at >= model.KeelMin) {
                    Vector2[] outline = model.Outline(at);
                    edge = outline[outline.Length - 1];
                } else if (model.Stern != null && model.KeelMin - at <= model.Stern.Shape.SternLength) {
                    edge = HullMath.EndEdge(model, false, (model.KeelMin - at) / model.Stern.Shape.SternLength);
                } else {
                    break;
                }
                if (edge.x > 0.5f) {
                    sight = Mathf.Max(sight, edge.y);
                }
            }
            float floor = model.FloorAt(z);
            float seat = sight + SightClearance - EyeAboveSeat;
            return seat - floor > MinPlatform ? seat : floor;
        }

        // The helm's platform and the stairs ahead of it, along the ship and across it.
        internal static (float zMin, float zMax, float halfWidth) Footprint(ShipModel model, PartRecord helm) {
            float seat = Seat(model, helm.Z);
            if (seat <= model.FloorAt(helm.Z)) {
                return (helm.Z - 0.3f, helm.Z + 0.6f, 0.65f);
            }
            Flight flight = StairsFrom(model, helm.Z + Front, seat);
            return (helm.Z + Back, flight.End, -Port(flight));
        }

        // The bench and tiller stand about the seat where the Karve's do, as a launched ship keeps the Karve's helm.
        internal static void Build(PartGeometry g, ShipModel model, PartRecord p) {
            float floor = model.FloorAt(p.Z);
            float seat = Seat(model, p.Z);
            if (seat > floor) {
                Platform(g, model, p.Z, floor, seat);
            }
            MeshData dark = g.Mesh(MatKind.Dark);
            dark.Beam(new Vector3(-0.46f, seat + 0.23f, p.Z - 0.065f), new Vector3(0.46f, seat + 0.23f, p.Z - 0.065f), Vector3.up, 0.35f, 0.46f);
            Vector3 post = new Vector3(0.62f, seat + 1.12f, p.Z + 0.45f);
            dark.Beam(new Vector3(post.x, seat, post.z), post, Vector3.forward, 0.14f, 0.14f);
            dark.Beam(post, new Vector3(0.3f, seat + 0.95f, p.Z + 0.12f), Vector3.up, 0.07f, 0.07f);
            g.Box(new Vector3(0, seat + 0.45f, p.Z), new Vector3(0.95f, 0.9f, 0.6f), Quaternion.identity, buildOnly: true);
        }

        private static void Platform(PartGeometry g, ShipModel model, float z, float floor, float seat) {
            const float postHalf = 0.08f, rimDepth = 0.18f, rimWidth = 0.1f;
            MeshData dark = g.Mesh(MatKind.Dark);
            float back = z + Back;
            float front = z + Front;
            Flight flight = StairsFrom(model, front, seat);
            float port = Port(flight);
            float px = HalfWidth - postHalf - 0.02f, pp = port + postHalf + 0.02f;
            float pz0 = back + postHalf + 0.02f, pz1 = front - postHalf - 0.02f;
            float rim = seat - 0.06f - rimDepth * 0.5f;
            float clear = seat - 0.06f - rimDepth - floor;
            bool railed = seat - floor > RailedFrom;
            PartBuilder.Boards(g.Mesh(MatKind.Wood), back, front, new PartBuilder.Row(port, HalfWidth, seat));
            foreach (float pz in new[] { pz0, (pz0 + pz1) * 0.5f, pz1 }) {
                dark.Beam(new Vector3(pp, rim, pz), new Vector3(px, rim, pz), Vector3.up, rimWidth, rimDepth);
            }
            foreach (float sx in new[] { 1f, -1f }) {
                float x = sx > 0f ? px : pp;
                dark.Beam(new Vector3(x, rim, pz0), new Vector3(x, rim, pz1), Vector3.up, rimWidth, rimDepth);
                foreach (float pz in new[] { pz0, pz1 }) {
                    float top = railed ? seat + RailHeight + 0.06f : seat - 0.02f;
                    dark.Beam(new Vector3(x, model.FloorAt(pz) - 0.05f, pz), new Vector3(x, top, pz), Vector3.forward, postHalf * 2f, postHalf * 2f);
                    if (clear > 0.5f) {
                        float knee = Mathf.Min(0.42f, clear - 0.1f);
                        float inward = pz == pz0 ? 1f : -1f;
                        Vector3 foot = new Vector3(x, rim - rimDepth * 0.5f - knee, pz);
                        dark.Beam(foot, new Vector3(x, rim, pz + inward * (knee + rimDepth * 0.5f)), Vector3.right, 0.09f, 0.09f);
                        dark.Beam(foot, new Vector3(x - sx * (knee + rimDepth * 0.5f), rim, pz), Vector3.forward, 0.09f, 0.09f);
                    }
                }
                if (railed) {
                    Rails(dark, new Vector3(x, seat, pz0), new Vector3(x, seat, pz1), 0.45f);
                    g.Box(new Vector3(x, seat + RailHeight * 0.5f, (pz0 + pz1) * 0.5f), new Vector3(0.08f, RailHeight, pz1 - pz0), Quaternion.identity);
                }
            }
            if (railed) {
                Across(g, dark, pp, px, seat, pz0);
                if (flight.X < 0f) {
                    Across(g, dark, flight.X + StairHalfWidth + StringerWidth, px, seat, pz1);
                }
            }
            g.Box(new Vector3((port + HalfWidth) * 0.5f, (floor + seat) * 0.5f, (back + front) * 0.5f), new Vector3(HalfWidth - port, seat - floor, front - back), Quaternion.identity);
            Stairs(g, model, flight, railed);
        }

        // Rails across the platform at z.
        private static void Across(PartGeometry g, MeshData dark, float x0, float x1, float seat, float z) {
            Rails(dark, new Vector3(x0, seat, z), new Vector3(x1, seat, z), 0.45f);
            g.Box(new Vector3((x0 + x1) * 0.5f, seat + RailHeight * 0.5f, z), new Vector3(x1 - x0, RailHeight, 0.08f), Quaternion.identity);
        }

        // A hand rail above the line from a to b, with a thinner one `lower` above it.
        private static void Rails(MeshData dark, Vector3 a, Vector3 b, float lower) {
            dark.Beam(a + Vector3.up * RailHeight, b + Vector3.up * RailHeight, Vector3.up, 0.09f, 0.07f);
            dark.Beam(a + Vector3.up * lower, b + Vector3.up * lower, Vector3.up, 0.05f, 0.06f);
        }

        private static void Stairs(PartGeometry g, ShipModel model, Flight flight, bool railed) {
            if (flight.Steps == 1) {
                return;
            }
            MeshData wood = g.Mesh(MatKind.Wood);
            MeshData dark = g.Mesh(MatKind.Dark);
            const float nose = 0.02f, letIn = 0.02f;
            for (int i = 1; i < flight.Steps; i++) {
                float z = flight.Z + StairRun * (i - 1);
                PartBuilder.Boards(wood, z, z + StairRun + nose, new PartBuilder.Row(flight.X - StairHalfWidth - letIn, flight.X + StairHalfWidth + letIn, flight.Top - flight.Rise * i));
            }
            float end = flight.Z + StairRun * (flight.Steps - 1);
            // From the platform's edge to the deck, deep enough to hold both ends of every step.
            float past = flight.End + 1f;
            List<Vector2> side = new List<Vector2> {
                new Vector2(flight.Z, flight.Nosing(flight.Z) + StringerOver), new Vector2(past, flight.Nosing(past) + StringerOver),
                new Vector2(past, flight.Nosing(past) - flight.Rise - StringerUnder), new Vector2(flight.Z, flight.Nosing(flight.Z) - flight.Rise - StringerUnder),
            };
            side = MeshData.Clip(side, new Vector2(0f, flight.Top), Vector2.down);
            Vector2 nearFoot = new Vector2(end - StairRun, model.FloorAt(end - StairRun) - 0.03f);
            Vector2 farFoot = new Vector2(flight.End, model.FloorAt(flight.End) - 0.03f);
            Vector2 up = Vector2.Perpendicular(farFoot - nearFoot);
            side = MeshData.Clip(side, nearFoot, up.y > 0f ? up : -up);
            Vector2 grain = new Vector2(StairRun, -flight.Rise).normalized;
            foreach (float sx in new[] { 1f, -1f }) {
                float x = flight.X + sx * (StairHalfWidth + StringerWidth * 0.5f);
                dark.Panel(side, x - StringerWidth * 0.5f, x + StringerWidth * 0.5f, grain);
                if (railed == false) {
                    continue;
                }
                float head = flight.Z - 0.1f;
                float foot = end - 0.05f;
                int posts = Mathf.Max(1, Mathf.RoundToInt((foot - head) / 1.1f));
                for (int k = 0; k <= posts; k++) {
                    float z = Mathf.Lerp(head, foot, k / (float)posts);
                    float at = k == 0 ? flight.Top : flight.Nosing(z);
                    float size = k == 0 || k == posts ? 0.12f : 0.07f;
                    float down = k == posts ? model.FloorAt(z) - 0.03f : at - 0.1f;
                    dark.Beam(new Vector3(x, down, z), new Vector3(x, at + RailHeight + (size > 0.1f ? 0.06f : 0f), z), Vector3.forward, size, size);
                }
                Rails(dark, new Vector3(x, flight.Top, head), new Vector3(x, flight.Nosing(foot), foot), 0.45f);
            }
            g.Slab(flight.Z, flight.Top - flight.Rise * 0.5f, flight.End, flight.Nosing(flight.End) - flight.Rise * 0.5f, flight.X - StairHalfWidth, flight.X + StairHalfWidth, 0.12f);
        }
    }
}
