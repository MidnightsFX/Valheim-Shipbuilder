using Shipbuilder.modules.Parts;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // Builds a piece's meshes and colliders from the ship it is part of. It only reads the model, so the
    // slipway, the placement preview and the launched ship all get the same shape from the same pieces.
    internal static class PartBuilder {
        private const float Skin = 0.05f;
        private const float Lap = 0.035f;
        private const float StepLength = 0.5f;
        private const float BoardWidth = 0.25f;
        private const float FrameSpacing = 1.2f;
        private const float TreadLength = 0.4f;
        // Valheim does not stop the camera at a ship's walls. A seated helmsman's camera follows a few metres
        // behind them, about this far above their seat and level with their eyes when they look at the horizon,
        // so a helm sunk between tall sides looks out through the stern.
        private const float EyeAboveSeat = 1.8f, SightClearance = 0.3f;
        private const float MinPlatform = 0.15f, PlatformBack = -0.9f, PlatformFront = 0.6f, PlatformHalfWidth = 0.85f;
        private const float StairRise = 0.25f, StairRun = 0.35f, StairHalfWidth = 0.55f;
        // The planks texture (tools/TextureGen) has four strips, each 2 m of one plank, from the bottom: two hull
        // planks, the top plank under the gunwale and a deck board.
        private const float StripLength = 2f;
        private const int TopStrip = 2, DeckStrip = 3;
        private static readonly int[] BoxSplits = { 0, 3, 6, HullMath.SectionPoints - 1 };
        private static readonly float[] Sides = { 1f, -1f };

        internal static PartGeometry Build(ShipModel model, PartRecord part) {
            PartGeometry g = new PartGeometry { Wood = part.Shape.Wood, Sail = part.Shape.Sail, Metal = part.Shape.Metal, Level = part.Shape.Level };
            switch (part.Def.Role) {
                case PartRole.Keel: Keel(g, part); break;
                case PartRole.Rib: Rib(g, model, part); break;
                case PartRole.Hull: Hull(g, model, part); break;
                case PartRole.Strake: Strake(g, model, part); break;
                case PartRole.Deck: Deck(g, model, part); break;
                case PartRole.Rail: Rail(g, model, part); break;
                case PartRole.Bow: End(g, model, part, true); break;
                case PartRole.Stern: End(g, model, part, false); break;
                case PartRole.Mast: Masts.Mast(g, model, part); break;
                case PartRole.Sail: Masts.Sail(g, model, part); break;
                case PartRole.Helm: Helm(g, model, part); break;
                case PartRole.Barrel: Barrel(g, model, part); break;
                case PartRole.Crate: Crate(g, model, part); break;
                case PartRole.Lantern:
                case PartRole.MistLight: Lights.Build(g, model, part); break;
                case PartRole.Shields: Shields.Build(g, model, part); break;
                case PartRole.Ladder: Ladders.Build(g, model, part); break;
                case PartRole.Turret: Turrets.Build(g, model, part); break;
                case PartRole.Catapult: Catapults.Build(g, model, part); break;
            }
            return g;
        }

        private static Vector2[] Ring(ShipModel model, float z) {
            Vector2[] ring = new Vector2[HullMath.SectionPoints];
            HullMath.Profile(model.SectionAt(z), model.Gunwale(z), ring);
            return ring;
        }

        private static List<float> Steps(float zMin, float zMax) {
            int n = Mathf.Max(1, Mathf.CeilToInt((zMax - zMin) / StepLength - 0.01f));
            List<float> zs = new List<float>(n + 1);
            for (int j = 0; j <= n; j++) {
                zs.Add(Mathf.Lerp(zMin, zMax, j / (float)n));
            }
            return zs;
        }

        private static Vector2 Outward(Vector2[] ring, int i) {
            Vector2 tangent = ring[Mathf.Min(i + 1, ring.Length - 1)] - ring[Mathf.Max(i - 1, 0)];
            Vector2 n = new Vector2(tangent.y, -tangent.x);
            return n.sqrMagnitude < 1e-8f ? Vector2.right : n.normalized;
        }

        private static void Keel(PartGeometry g, PartRecord p) {
            float k = p.Shape.KeelSize;
            MeshData dark = g.Mesh(MatKind.Dark);
            dark.Beam(new Vector3(0, -k * 0.5f, p.ZMin), new Vector3(0, -k * 0.5f, p.ZMax), Vector3.up, k, k);
            dark.Beam(new Vector3(0, Skin + k * 0.2f, p.ZMin), new Vector3(0, Skin + k * 0.2f, p.ZMax), Vector3.up, k * 0.8f, k * 0.4f);
            Fittings.Keel(g, p.Shape, p.ZMin, p.ZMax);
            g.Box(new Vector3(0, -k * 0.5f, p.Z), new Vector3(k, k, p.Length), Quaternion.identity);
        }

        private static void Rib(PartGeometry g, ShipModel model, PartRecord p) {
            Vector2[] ring = model.Outline(p.Z);
            MeshData mesh = g.Mesh(MatKind.Dark);
            foreach (float sx in Sides) {
                Vector3 previous = default;
                for (int i = 0; i < ring.Length; i++) {
                    Vector2 inset = ring[i] - Outward(ring, i) * 0.07f;
                    Vector3 point = new Vector3(sx * Mathf.Max(0f, inset.x), Mathf.Max(0.02f, inset.y), p.Z);
                    if (i > 0) {
                        mesh.Beam(previous, point, Vector3.forward, 0.12f, 0.1f);
                    }
                    previous = point;
                }
                for (int c = 1; c < BoxSplits.Length; c++) {
                    Vector2 a = Mirror(ring[BoxSplits[c - 1]], sx);
                    Vector2 b = Mirror(ring[BoxSplits[c]], sx);
                    g.SectionBox(a, b, p.Z - 0.06f, p.Z + 0.06f, 0.12f, buildOnly: true);
                }
            }
            if (p.Shape.Level >= 3) {
                float y = model.FloorAt(p.Z) + 0.025f;
                float hw = HullMath.WidthAt(ring, y) - Skin - 0.02f;
                if (hw > 0.3f) {
                    mesh.Beam(new Vector3(-hw, y, p.Z), new Vector3(hw, y, p.Z), Vector3.up, 0.24f, 0.05f);
                }
            }
        }

        private static Vector2 Mirror(Vector2 v, float sx) => new Vector2(v.x * sx, v.y);

        private static void Hull(PartGeometry g, ShipModel model, PartRecord p) {
            List<float> zs = Steps(p.ZMin, p.ZMax);
            List<Vector2[]> rings = zs.Select(z => Ring(model, z)).ToList();
            Planking(g.Mesh(Planks(p)), g.Mesh(MatKind.Wood), zs, rings, PlankEdges(model, true, false), 0, model.StrakeAt(p.Z) <= 0.01f);
            GunwaleCap(g, model, zs, rings, z => model.StrakeAt(z) > 0.01f);
            HullBoxes(g, Ring(model, p.Z), p.ZMin, p.ZMax);
        }

        private static MatKind Planks(PartRecord p) => CeramicHull.On(p) ? MatKind.Ceramic : MatKind.Wood;

        // Boxes along the side up to the top of the hull planking, and up the upper strake when the outline has one.
        private static void HullBoxes(PartGeometry g, Vector2[] ring, float zMin, float zMax) {
            if (zMax - zMin < 0.02f) {
                return;
            }
            foreach (float sx in Sides) {
                for (int c = 1; c < BoxSplits.Length; c++) {
                    g.SectionBox(Mirror(ring[BoxSplits[c - 1]], sx), Mirror(ring[BoxSplits[c]], sx), zMin, zMax, 0.12f);
                }
            }
            if (ring.Length > HullMath.SectionPoints) {
                StrakeBoxes(g, ring, zMin, zMax);
            }
        }

        private static void StrakeBoxes(PartGeometry g, Vector2[] outline, float zMin, float zMax) {
            Vector2 tip = outline[HullMath.SectionPoints - 1];
            Vector2 top = outline[HullMath.SectionPoints];
            if ((top - tip).sqrMagnitude < 1e-4f) {
                return;
            }
            foreach (float sx in Sides) {
                g.SectionBox(Mirror(tip, sx), Mirror(top, sx), zMin, zMax, 0.12f);
            }
        }

        // Where the planks meet, as positions along a section's points (1.5 is halfway from point 1 to point 2):
        // the hull planking from the keel to point SectionPoints - 1, and the upper strake on to the point above.
        private static List<float> PlankEdges(ShipModel model, bool hull, bool strake) {
            List<float> edges = new List<float>();
            float top = HullMath.SectionPoints - 1;
            if (hull) {
                int n = model.HullPlanks;
                for (int k = 0; k <= n; k++) {
                    edges.Add(top * k / n);
                }
            }
            if (strake) {
                int m = Mathf.Max(1, model.StrakePlanks);
                for (int k = hull ? 1 : 0; k <= m; k++) {
                    edges.Add(top + k / (float)m);
                }
            }
            return edges;
        }

        // Lapped planks on both sides between consecutive sections, as on the vanilla boats: each plank's lower
        // edge stands out over the top of the plank below, except at the keel, and a strip closes the top edge.
        // Planks are counted up from the keel from `firstPlank`, so a strake's carry on from the hull's and each
        // plank keeps its place on the texture from piece to piece; `topPlank` says the last one is the side's top.
        // The inboard faces and the top edge go to `inside`, which is wood even where `mesh` is ceramic plating.
        private static void Planking(MeshData mesh, MeshData inside, List<float> zs, List<Vector2[]> rings, List<float> edges, int firstPlank, bool topPlank) {
            int rows = zs.Count;
            int planks = edges.Count - 1;
            foreach (float sx in Sides) {
                Vector3 Side(Vector2 v, float z) => new Vector3(sx * Mathf.Max(0f, v.x), v.y, z);
                Vector3 Facing(Vector2 n) => new Vector3(sx * n.x, n.y, 0f);

                int[] outerTop = null;
                int[] innerTop = null;
                for (int k = 0; k < planks; k++) {
                    float e0 = edges[k];
                    float e1 = edges[k + 1];
                    if (e1 - e0 < 0.001f) {
                        continue;
                    }
                    List<float> along = new List<float> { e0 };
                    for (int i = Mathf.FloorToInt(e0 + 0.001f) + 1; i < e1 - 0.001f; i++) {
                        along.Add(i);
                    }
                    along.Add(e1);
                    int plank = firstPlank + k;
                    int strip = topPlank && k == planks - 1 ? TopStrip : plank % 2;
                    float shift = PlankShift(plank);
                    Vector2 Uv(int j, float at) => StripUv(strip, zs[j] + shift, (at - e0) / (e1 - e0));

                    float lap = e0 < 0.001f ? 0f : Lap;
                    int[,] outer = new int[rows, along.Count];
                    int[,] inner = new int[rows, along.Count];
                    int[] foot = new int[rows];
                    outerTop = new int[rows];
                    innerTop = new int[rows];
                    for (int j = 0; j < rows; j++) {
                        for (int c = 0; c < along.Count; c++) {
                            float t = (along[c] - e0) / (e1 - e0);
                            Vector2 point = At(rings[j], along[c]);
                            Vector2 normal = NormalAt(rings[j], along[c]);
                            outer[j, c] = mesh.Add(Side(point + normal * (lap * (1f - t)), zs[j]), Uv(j, along[c]));
                            inner[j, c] = inside.Add(Side(point - normal * Skin, zs[j]), Uv(j, along[c]));
                        }
                        if (lap > 0f) {
                            foot[j] = mesh.Add(Side(At(rings[j], e0), zs[j]), Uv(j, e0));
                        }
                        outerTop[j] = inside == mesh ? outer[j, along.Count - 1] : inside.Add(mesh.Vertices[outer[j, along.Count - 1]], mesh.Uvs[outer[j, along.Count - 1]]);
                        innerTop[j] = inner[j, along.Count - 1];
                    }
                    for (int j = 0; j + 1 < rows; j++) {
                        for (int c = 0; c + 1 < along.Count; c++) {
                            Vector3 outward = Facing(NormalAt(rings[j], (along[c] + along[c + 1]) * 0.5f));
                            mesh.Quad(outer[j, c], outer[j, c + 1], outer[j + 1, c + 1], outer[j + 1, c], outward);
                            inside.Quad(inner[j, c], inner[j, c + 1], inner[j + 1, c + 1], inner[j + 1, c], -outward);
                        }
                        if (lap > 0f) {
                            Vector2 down = At(rings[j], e0 - 0.05f) - At(rings[j], e0 + 0.05f);
                            mesh.Quad(foot[j], outer[j, 0], outer[j + 1, 0], foot[j + 1], Facing(down));
                        }
                    }
                }
                if (outerTop == null) {
                    continue;
                }
                for (int j = 0; j + 1 < rows; j++) {
                    inside.Quad(outerTop[j], innerTop[j], innerTop[j + 1], outerTop[j + 1], Vector3.up);
                }
            }
        }

        // Where a point on a plank falls on the planks texture: `along` the plank in metres, `across` it from its
        // lower edge (0) to its upper edge (1). Kept a little inside the strip so filtering does not pick up the
        // strip beside it.
        internal static Vector2 StripUv(int strip, float along, float across) =>
            new Vector2(along / StripLength, (strip + Mathf.Lerp(0.03f, 0.97f, Mathf.Clamp01(across))) * 0.25f);


        // Each plank starts somewhere else along its strip, so the joints in neighbouring planks do not line up.
        // Hashed rather than stepped by a fixed amount, which lines the joints and nails up into diagonals.
        private static float PlankShift(int plank) {
            uint h = (uint)plank * 2654435761u;
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            return (h & 0xFFFF) / 65536f * StripLength;
        }

        private static Vector2 At(Vector2[] ring, float at) {
            int i = Mathf.Clamp(Mathf.FloorToInt(at), 0, ring.Length - 2);
            return Vector2.LerpUnclamped(ring[i], ring[i + 1], at - i);
        }

        private static Vector2 NormalAt(Vector2[] ring, float at) {
            int i = Mathf.Clamp(Mathf.FloorToInt(at), 0, ring.Length - 2);
            Vector2 n = Vector2.Lerp(Outward(ring, i), Outward(ring, i + 1), at - i);
            return n.sqrMagnitude < 1e-8f ? Vector2.right : n.normalized;
        }

        // The trim along the top edge, as bold as the ship's main tier: a pale cap over a dark wale on the
        // outside, studded with metal from the Swamp up.
        private struct TrimSize {
            public float CapWidth;
            public float CapHeight;
            public float WaleHeight;
            public float WaleDepth;
            public bool Studs;
        }

        private static TrimSize Trim(ShipModel model) {
            int level = model.MainLevel;
            return new TrimSize {
                CapWidth = Skin + 0.1f + 0.02f * level,
                CapHeight = 0.07f + 0.012f * level,
                WaleHeight = 0.1f + 0.015f * level,
                WaleDepth = 0.05f + 0.006f * level,
                Studs = level >= 2,
            };
        }

        // The trim along the top edge of the side, except where `skip` says.
        private static void GunwaleCap(PartGeometry g, ShipModel model, List<float> zs, List<Vector2[]> rings, Func<float, bool> skip = null) {
            TrimSize trim = Trim(model);
            MeshData cap = g.Mesh(MatKind.Trim);
            MeshData wale = g.Mesh(MatKind.Dark);
            for (int j = 0; j + 1 < zs.Count; j++) {
                if (skip != null && skip((zs[j] + zs[j + 1]) * 0.5f)) {
                    continue;
                }
                Vector2 a = CapAt(rings[j], trim);
                Vector2 b = CapAt(rings[j + 1], trim);
                Vector2 wa = WaleAt(rings[j], trim);
                Vector2 wb = WaleAt(rings[j + 1], trim);
                foreach (float sx in Sides) {
                    cap.Beam(new Vector3(sx * a.x, a.y, zs[j]), new Vector3(sx * b.x, b.y, zs[j + 1]), Vector3.up, trim.CapWidth, trim.CapHeight);
                    wale.Beam(new Vector3(sx * wa.x, wa.y, zs[j]), new Vector3(sx * wb.x, wb.y, zs[j + 1]), Vector3.up, trim.WaleDepth, trim.WaleHeight);
                    if (trim.Studs && j % 2 == 0) {
                        Vector2 m = (wa + wb) * 0.5f;
                        float size = trim.WaleHeight * 0.45f;
                        Vector3 c = new Vector3(sx * (m.x + trim.WaleDepth * 0.5f + size * 0.3f), m.y, (zs[j] + zs[j + 1]) * 0.5f);
                        g.Mesh(MatKind.Metal).Beam(c - Vector3.right * (size * 0.5f), c + Vector3.right * (size * 0.5f), Vector3.up, size, size);
                    }
                }
            }
        }

        // The middle of the cap on a section's top edge.
        private static Vector2 CapAt(Vector2[] ring, TrimSize trim) {
            int last = TopIndex(ring);
            return ring[last] - Outward(ring, last) * (Skin * 0.5f) + Vector2.up * (trim.CapHeight * 0.5f);
        }

        // The middle of the wale, on the outside of the top plank just under the cap.
        private static Vector2 WaleAt(Vector2[] ring, TrimSize trim) {
            int last = TopIndex(ring);
            Vector2 down = (ring[last - 1] - ring[last]).normalized;
            return ring[last] + down * (trim.WaleHeight * 0.5f + 0.02f) + Outward(ring, last) * (Lap * 0.5f + trim.WaleDepth * 0.5f);
        }

        // The top of the side at z, which way the side faces there and which way it runs down, and how far its
        // wale stands out from it: where shields hang.
        // The top of the planking at z, which way the side faces there, the way down it, how far the wale stands
        // out from it, and the height of the side's highest edge: the cap, or a rail along it. Past the keel's
        // ends z runs on along the bow or stern.
        internal static (Vector2 top, Vector2 outward, Vector2 down, float wale, float edge) SideTop(ShipModel model, float z) {
            Vector2[] ring = new Vector2[model.OutlinePoints];
            if (z > model.KeelMax && model.Bow != null) {
                HullMath.EndSection(model, true, Mathf.Min(1f, (z - model.KeelMax) / model.Bow.Shape.BowLength), ring);
            } else if (z < model.KeelMin && model.Stern != null) {
                HullMath.EndSection(model, false, Mathf.Min(1f, (model.KeelMin - z) / model.Stern.Shape.SternLength), ring);
            } else {
                model.Outline(Mathf.Clamp(z, model.KeelMin, model.KeelMax), ring);
            }
            int last = TopIndex(ring);
            TrimSize trim = Trim(model);
            float rail = model.Of(PartRole.Rail).Any(r => z >= r.ZMin - 0.01f && z <= r.ZMax + 0.01f) ? 0.1f : 0f;
            float edge = CapAt(ring, trim).y + trim.CapHeight * 0.5f + rail;
            return (ring[last], Outward(ring, last), (ring[last - 1] - ring[last]).normalized, Lap + trim.WaleDepth, edge);
        }

        // Where no strake stands the outline's strake point sits on the hull's top, so the top edge is the last
        // point that differs from the one below it.
        private static int TopIndex(Vector2[] ring) {
            int last = ring.Length - 1;
            while (last > 1 && (ring[last] - ring[last - 1]).sqrMagnitude < 1e-6f) {
                last--;
            }
            return last;
        }

        // The side carried on up from the top of the hull planking under it.
        private static void Strake(PartGeometry g, ShipModel model, PartRecord p) {
            List<float> zs = Steps(p.ZMin, p.ZMax);
            List<Vector2[]> outlines = zs.Select(z => model.Outline(z)).ToList();
            List<float> edges = PlankEdges(model, false, true);
            Planking(g.Mesh(Planks(p)), g.Mesh(MatKind.Wood), zs, outlines, edges, model.HullPlanks, true);
            GunwaleCap(g, model, zs, outlines);
            if (p.Shape.Level >= 3) {
                OarPorts(g.Mesh(MatKind.Dark), model, p, edges);
            }
            StrakeBoxes(g, model.Outline(p.Z), p.ZMin, p.ZMax);
        }

        // Covers over oar holes along the middle of the top plank, about one to each oarsman's room.
        private static void OarPorts(MeshData mesh, ShipModel model, PartRecord p, List<float> edges) {
            float e0 = edges[edges.Count - 2];
            float e1 = edges[edges.Count - 1];
            float mid = (e0 + e1) * 0.5f;
            int n = Mathf.Max(1, Mathf.RoundToInt(p.Length / 1.2f));
            for (int i = 0; i < n; i++) {
                float z = Mathf.Lerp(p.ZMin, p.ZMax, (i + 0.5f) / n);
                Vector2[] outline = model.Outline(z);
                Vector2 normal = NormalAt(outline, mid);
                Vector2 c = At(outline, mid) + normal * (Lap * 0.5f + 0.004f);
                float radius = Mathf.Min((At(outline, e1) - At(outline, e0)).magnitude * 0.3f, 0.12f);
                foreach (float sx in Sides) {
                    mesh.Disc(new Vector3(sx * c.x, c.y, z), new Vector3(sx * normal.x, normal.y, 0f), Vector3.forward, radius);
                }
            }
        }

        private static void Deck(PartGeometry g, ShipModel model, PartRecord p) {
            List<float> zs = Steps(p.ZMin, p.ZMax);
            List<Row> floor = new List<Row>();
            foreach (float z in zs) {
                float y = model.FloorAt(z);
                float hw = Mathf.Max(0.1f, HullMath.WidthAt(Ring(model, z), y) - 0.03f);
                floor.Add(new Row(-hw, hw, y));
            }
            Boards(g.Mesh(MatKind.Wood), zs, floor);
            Frames(g.Mesh(MatKind.Dark), model, p.ZMin, p.ZMax);
            foreach (List<float> run in Runs(zs, z => model.LedgeAt(z) > 0f)) {
                Ledge(g, model, run);
            }
            foreach ((float z0, float z1) in Spans(p.ZMin, p.ZMax, 2.5f)) {
                FloorBoxes(g, model, z0, z1, true);
            }
        }

        private static IEnumerable<(float, float)> Spans(float zMin, float zMax, float longest) {
            int n = Mathf.Max(1, Mathf.CeilToInt((zMax - zMin) / longest - 0.01f));
            for (int i = 0; i < n; i++) {
                yield return (Mathf.Lerp(zMin, zMax, i / (float)n), Mathf.Lerp(zMin, zMax, (i + 1) / (float)n));
            }
        }

        // The stretches of two or more of `zs` in a row where `where` holds.
        private static IEnumerable<List<float>> Runs(List<float> zs, Func<float, bool> where) {
            List<float> run = new List<float>();
            foreach (float z in zs) {
                if (where(z)) {
                    run.Add(z);
                    continue;
                }
                if (run.Count > 1) {
                    yield return run;
                }
                run = new List<float>();
            }
            if (run.Count > 1) {
                yield return run;
            }
        }

        // What a launched ship, and a deck piece on the slipway, stand on from z0 to z1: the floor, and along the
        // sides the ledges and their benches, each solid down to the floor.
        internal static void FloorBoxes(PartGeometry g, ShipModel model, float z0, float z1, bool buildOnly) {
            float zc = (z0 + z1) * 0.5f;
            float f0 = model.FloorAt(z0);
            float f1 = model.FloorAt(z1);
            float hw = HullMath.WidthAt(Ring(model, zc), model.FloorAt(zc)) - 0.03f;
            g.Slab(z0, f0, z1, f1, -hw, hw, 0.08f, buildOnly);
            float ledge = model.LedgeAt(zc);
            if (ledge <= 0f) {
                return;
            }
            float front = model.LedgeFront(zc);
            float back = front + model.LedgeWidth(zc);
            float bench = front - ShipModel.BenchDepth;
            foreach (float sx in Sides) {
                g.Slab(z0, model.Top(z0) - ShipModel.LedgeBelowTop, z1, model.Top(z1) - ShipModel.LedgeBelowTop,
                    Mathf.Min(sx * front, sx * back), Mathf.Max(sx * front, sx * back), ledge, buildOnly);
                if (model.HasBench(zc)) {
                    g.Slab(z0, f0 + ledge * 0.5f, z1, f1 + ledge * 0.5f, Mathf.Min(sx * bench, sx * front), Mathf.Max(sx * bench, sx * front), ledge * 0.5f, buildOnly);
                }
            }
        }

        // Frames up the inside of the side between the ribs, from the floor to the top edge. They are placed by
        // their distance from the middle of the keel, so neighbouring deck pieces neither double nor skip one.
        private static void Frames(MeshData mesh, ShipModel model, float zMin, float zMax) {
            float size = FrameSize(model);
            int first = Mathf.CeilToInt((zMin - model.Mid) / FrameSpacing - 0.001f);
            for (int k = first; model.Mid + k * FrameSpacing < zMax - 0.001f; k++) {
                float z = model.Mid + k * FrameSpacing;
                if (model.Ribs.Any(r => Mathf.Abs(r.Z - z) < 0.4f)) {
                    continue;
                }
                Frame(mesh, model.Outline(z), z, model.FloorAt(z), size);
            }
        }

        private static float FrameSize(ShipModel model) => 0.1f + 0.01f * model.MainLevel;

        // A frame on each side up the inside of the section `ring` at z, from height `from` to the top edge.
        private static void Frame(MeshData mesh, Vector2[] ring, float z, float from, float size) {
            List<Vector2> points = new List<Vector2>();
            Vector2 previous = default;
            for (int i = 0; i < ring.Length; i++) {
                Vector2 inset = ring[i] - Outward(ring, i) * (Skin + size * 0.6f);
                inset.x = Mathf.Max(0f, inset.x);
                if (inset.y >= from) {
                    if (points.Count == 0 && i > 0) {
                        points.Add(Vector2.Lerp(previous, inset, (from - previous.y) / Mathf.Max(1e-4f, inset.y - previous.y)));
                    }
                    points.Add(inset);
                }
                previous = inset;
            }
            foreach (float sx in Sides) {
                for (int i = 1; i < points.Count; i++) {
                    mesh.Beam(new Vector3(sx * points[i - 1].x, points[i - 1].y, z), new Vector3(sx * points[i].x, points[i].y, z), Vector3.forward, size * 1.2f, size);
                }
            }
        }

        // The walkway along each side where the side stands too tall to shoot over from the floor: boards on posts
        // and knees from the floor, under a dark edge, with a bench along its front where it is too high to step
        // up onto in one stride.
        private static void Ledge(PartGeometry g, ShipModel model, List<float> zs) {
            MeshData wood = g.Mesh(MatKind.Wood);
            MeshData dark = g.Mesh(MatKind.Dark);
            List<Row> right = zs.Select(z => new Row(model.LedgeFront(z), model.LedgeFront(z) + model.LedgeWidth(z), model.Top(z) - ShipModel.LedgeBelowTop)).ToList();
            Boards(wood, zs, right);
            Boards(wood, zs, right.Select(r => new Row(-r.X1, -r.X0, r.Y)).ToList());
            foreach (float sx in Sides) {
                for (int j = 0; j + 1 < zs.Count; j++) {
                    dark.Beam(new Vector3(sx * (right[j].X0 + 0.04f), right[j].Y - 0.1f, zs[j]), new Vector3(sx * (right[j + 1].X0 + 0.04f), right[j + 1].Y - 0.1f, zs[j + 1]), Vector3.up, 0.08f, 0.14f);
                }
            }
            foreach (List<float> run in Runs(zs, model.HasBench)) {
                List<Row> bench = run.Select(z => new Row(model.LedgeFront(z) - ShipModel.BenchDepth, model.LedgeFront(z), model.FloorAt(z) + model.LedgeAt(z) * 0.5f)).ToList();
                Boards(wood, run, bench);
                Boards(wood, run, bench.Select(r => new Row(-r.X1, -r.X0, r.Y)).ToList());
                foreach (float sx in Sides) {
                    for (int j = 0; j + 1 < run.Count; j++) {
                        float height = (bench[j].Y + bench[j + 1].Y) * 0.5f - (model.FloorAt(run[j]) + model.FloorAt(run[j + 1])) * 0.5f;
                        dark.Beam(new Vector3(sx * (bench[j].X0 + 0.03f), bench[j].Y - height * 0.5f, run[j]), new Vector3(sx * (bench[j + 1].X0 + 0.03f), bench[j + 1].Y - height * 0.5f, run[j + 1]), Vector3.up, 0.06f, height);
                    }
                }
            }
            float size = FrameSize(model);
            int first = Mathf.CeilToInt((zs[0] - model.Mid) / FrameSpacing - 0.001f);
            for (int k = first; model.Mid + k * FrameSpacing < zs[zs.Count - 1] - 0.001f; k++) {
                float z = model.Mid + k * FrameSpacing;
                float floor = model.FloorAt(z);
                float top = model.Top(z) - ShipModel.LedgeBelowTop - 0.06f;
                float front = model.LedgeFront(z) + 0.08f;
                float wall = HullMath.WidthAt(model.Outline(z), floor + 0.15f) - Skin - size;
                foreach (float sx in Sides) {
                    dark.Beam(new Vector3(sx * front, floor, z), new Vector3(sx * front, top, z), Vector3.forward, size, size);
                    dark.Beam(new Vector3(sx * wall, floor + 0.15f, z), new Vector3(sx * (front + 0.06f), top - 0.04f, z), Vector3.forward, size, size);
                }
            }
        }

        // One row of boards: from X0 to X1 across the ship at height Y.
        private struct Row {
            public float X0;
            public float X1;
            public float Y;

            public Row(float x0, float x1, float y) {
                X0 = x0;
                X1 = x1;
                Y = y;
            }
        }

        // Boards laid along the ship, through `rows` at `zs`: a floor, a stair tread, a ledge or a platform. Board
        // edges are fixed across the ship, so they line up from one piece to the next, and the outer boards
        // narrow where the rows do.
        private static void Boards(MeshData mesh, List<float> zs, List<Row> rows) {
            const float thickness = 0.06f;
            int count = zs.Count;
            int first = Mathf.FloorToInt(rows.Min(r => r.X0) / BoardWidth);
            int last = Mathf.CeilToInt(rows.Max(r => r.X1) / BoardWidth);
            for (int b = first; b < last; b++) {
                float x0 = b * BoardWidth;
                if (rows.All(r => Mathf.Min(x0 + BoardWidth, r.X1) - Mathf.Max(x0, r.X0) < 0.005f)) {
                    continue;
                }
                float shift = PlankShift(b + 100);
                int[] left = new int[count];
                int[] right = new int[count];
                for (int j = 0; j < count; j++) {
                    float a = Mathf.Clamp(x0, rows[j].X0, rows[j].X1);
                    float c = Mathf.Clamp(x0 + BoardWidth, rows[j].X0, rows[j].X1);
                    left[j] = mesh.Add(new Vector3(a, rows[j].Y, zs[j]), StripUv(DeckStrip, zs[j] + shift, (a - x0) / BoardWidth));
                    right[j] = mesh.Add(new Vector3(c, rows[j].Y, zs[j]), StripUv(DeckStrip, zs[j] + shift, (c - x0) / BoardWidth));
                }
                for (int j = 0; j + 1 < count; j++) {
                    mesh.Quad(left[j], right[j], right[j + 1], left[j + 1], Vector3.up);
                }
            }
            int[,] v = new int[count, 4];
            for (int j = 0; j < count; j++) {
                Row r = rows[j];
                Vector2 uv = StripUv(DeckStrip, zs[j], 0.5f);
                v[j, 0] = mesh.Add(new Vector3(r.X0, r.Y, zs[j]), uv);
                v[j, 1] = mesh.Add(new Vector3(r.X1, r.Y, zs[j]), uv);
                v[j, 2] = mesh.Add(new Vector3(r.X1, r.Y - thickness, zs[j]), uv);
                v[j, 3] = mesh.Add(new Vector3(r.X0, r.Y - thickness, zs[j]), uv);
            }
            for (int j = 0; j + 1 < count; j++) {
                mesh.Quad(v[j, 3], v[j, 2], v[j + 1, 2], v[j + 1, 3], Vector3.down);
                mesh.Quad(v[j, 1], v[j, 2], v[j + 1, 2], v[j + 1, 1], Vector3.right);
                mesh.Quad(v[j, 0], v[j, 3], v[j + 1, 3], v[j + 1, 0], Vector3.left);
            }
        }

        private static void Boards(MeshData mesh, float z0, float z1, Row row) => Boards(mesh, new List<float> { z0, z1 }, new List<Row> { row, row });

        // A rail along the top of the gunwale cap.
        private static void Rail(PartGeometry g, ShipModel model, PartRecord p) {
            List<float> zs = Steps(p.ZMin, p.ZMax);
            TrimSize trim = Trim(model);
            List<Vector2> tops = new List<Vector2>();
            List<Vector2> rails = new List<Vector2>();
            foreach (float z in zs) {
                Vector2[] outline = model.Outline(z);
                tops.Add(outline[outline.Length - 1]);
                rails.Add(CapAt(outline, trim) + Vector2.up * (trim.CapHeight * 0.5f + 0.05f));
            }
            MeshData mesh = g.Mesh(MatKind.Dark);
            Vector2 mid = Vector2.zero;
            foreach (Vector2 t in tops) {
                mid += t / tops.Count;
            }
            foreach (float sx in Sides) {
                for (int j = 0; j + 1 < zs.Count; j++) {
                    mesh.Beam(new Vector3(sx * rails[j].x, rails[j].y, zs[j]), new Vector3(sx * rails[j + 1].x, rails[j + 1].y, zs[j + 1]), Vector3.up, 0.1f, 0.1f);
                }
                g.Box(new Vector3(sx * mid.x, mid.y + 0.25f, p.Z), new Vector3(0.12f, 0.5f, p.Length), Quaternion.identity);
            }
            Fittings.Rail(g, p.Shape, zs, rails, 0.05f);
        }

        private static void End(PartGeometry g, ShipModel model, PartRecord p, bool bow) {
            const int steps = 10;
            List<float> zs = new List<float>();
            List<Vector2[]> rings = new List<Vector2[]>();
            for (int j = 0; j <= steps; j++) {
                Vector2[] ring = new Vector2[model.OutlinePoints];
                zs.Add(HullMath.EndSection(model, bow, j / (float)steps, ring));
                rings.Add(ring);
            }
            float z0 = bow ? model.KeelMax : model.KeelMin;
            Planking(g.Mesh(Planks(p)), g.Mesh(MatKind.Wood), zs, rings, PlankEdges(model, true, model.StrakeAt(z0) > 0.01f), 0, true);
            GunwaleCap(g, model, zs, rings);

            Ornaments.Add(g, model, p.Shape, bow);
            EndFloor(g, model, bow);

            for (int c = 0; c < 3; c++) {
                int j0 = c * steps / 3;
                int j1 = (c + 1) * steps / 3;
                Vector2[] ring = rings[(j0 + j1) / 2];
                HullBoxes(g, ring, Mathf.Min(zs[j0], zs[j1]), Mathf.Max(zs[j0], zs[j1]));
            }
        }

        internal struct Tread {
            public float Z0;
            public float Z1;
            public float Y;
            public float HalfWidth;
        }

        // The floor carried on into the bow or stern as treads rising with it, Z0 the end nearer the keel, as
        // far as the hull is wide enough to stand in.
        internal static List<Tread> EndTreads(ShipModel model, bool bow) {
            List<Tread> treads = new List<Tread>();
            PartRecord end = bow ? model.Bow : model.Stern;
            if (end == null) {
                return treads;
            }
            float length = bow ? end.Shape.BowLength : end.Shape.SternLength;
            float z0 = bow ? model.KeelMax : model.KeelMin;
            float dir = bow ? 1f : -1f;
            Vector2[] ring = new Vector2[model.OutlinePoints];
            int count = Mathf.FloorToInt(length / TreadLength);
            for (int i = 0; i < count; i++) {
                float va = i * TreadLength / length;
                float vb = (i + 1) * TreadLength / length;
                float y = HullMath.EndFloor(model, bow, vb);
                HullMath.EndSection(model, bow, vb, ring);
                float hw = HullMath.WidthAt(ring, y) - 0.03f;
                if (hw < 0.35f || ring[0].y > y - 0.1f) {
                    break;
                }
                treads.Add(new Tread { Z0 = z0 + dir * va * length, Z1 = z0 + dir * vb * length, Y = y, HalfWidth = hw });
            }
            return treads;
        }

        // The treads with a dark riser in front of each step, a ramp under them to walk on, and frames up the
        // inside of the bow or stern.
        private static void EndFloor(PartGeometry g, ShipModel model, bool bow) {
            PartRecord end = bow ? model.Bow : model.Stern;
            float length = bow ? end.Shape.BowLength : end.Shape.SternLength;
            MeshData wood = g.Mesh(MatKind.Wood);
            MeshData dark = g.Mesh(MatKind.Dark);
            float z0 = bow ? model.KeelMax : model.KeelMin;
            List<Tread> treads = EndTreads(model, bow);
            float below = model.FloorAt(z0);
            Vector2 previous = new Vector2(z0, below);
            foreach (Tread t in treads) {
                Boards(wood, Mathf.Min(t.Z0, t.Z1), Mathf.Max(t.Z0, t.Z1), new Row(-t.HalfWidth, t.HalfWidth, t.Y));
                if (t.Y - below > 0.02f) {
                    float y = (below + t.Y) * 0.5f - 0.03f;
                    dark.Beam(new Vector3(-t.HalfWidth, y, t.Z0), new Vector3(t.HalfWidth, y, t.Z0), Vector3.up, 0.04f, t.Y - below + 0.06f);
                }
                Vector2 middle = new Vector2((t.Z0 + t.Z1) * 0.5f, t.Y);
                g.Slab(previous.x, previous.y, middle.x, middle.y, -t.HalfWidth, t.HalfWidth, 0.1f);
                previous = middle;
                below = t.Y;
            }
            if (treads.Count > 0) {
                Tread last = treads[treads.Count - 1];
                g.Slab(previous.x, previous.y, last.Z1, last.Y, -last.HalfWidth, last.HalfWidth, 0.1f);
            }
            Vector2[] ring = new Vector2[model.OutlinePoints];
            int frames = Mathf.Max(1, Mathf.RoundToInt(length / FrameSpacing));
            for (int i = 1; i <= frames; i++) {
                float v = i / (frames + 1f);
                float z = HullMath.EndSection(model, bow, v, ring);
                Frame(dark, ring, z, Mathf.Max(HullMath.EndFloor(model, bow, v), ring[0].y), FrameSize(model));
            }
        }

        // A sheet across the hull's opening, stern tip to bow tip, for the water mask shader: the sea is not drawn
        // where the sheet shows, as in the vanilla boats. It faces up only, so it has to stay below the camera of
        // anyone on deck: just under the top edge of a low hull, and not much above the floor of a tall one.
        internal static MeshData WaterMask(ShipModel model) {
            const float belowTop = 0.05f, aboveDeck = 0.6f, intoWall = 0.03f, endSteps = 8;
            List<(float z, Vector2[] ring, float deck)> sections = new List<(float, Vector2[], float)>();
            foreach (bool bow in new[] { false, true }) {
                if ((bow ? model.Bow : model.Stern) == null) {
                    continue;
                }
                for (int j = 1; j <= endSteps; j++) {
                    Vector2[] ring = new Vector2[model.OutlinePoints];
                    float z = HullMath.EndSection(model, bow, j / endSteps, ring);
                    sections.Add((z, ring, HullMath.EndFloor(model, bow, j / endSteps)));
                }
            }
            foreach (float z in Steps(model.KeelMin, model.KeelMax)) {
                sections.Add((z, model.Outline(z), model.FloorAt(z)));
            }
            sections.Sort((a, b) => a.z.CompareTo(b.z));

            MeshData mesh = new MeshData();
            int previousLeft = -1, previousRight = -1;
            foreach ((float z, Vector2[] ring, float deck) in sections) {
                float top = ring[ring.Length - 1].y;
                float bottom = ring[0].y;
                float y = Mathf.Min(top - belowTop, Mathf.Max(deck, bottom) + aboveDeck);
                float hw = y > bottom ? Mathf.Max(0f, HullMath.WidthAt(ring, y) - intoWall) : 0f;
                int left = mesh.Add(new Vector3(-hw, y, z), Vector2.zero);
                int right = mesh.Add(new Vector3(hw, y, z), Vector2.zero);
                if (previousLeft >= 0) {
                    mesh.Quad(previousLeft, previousRight, right, left, Vector3.up);
                }
                previousLeft = left;
                previousRight = right;
            }
            return mesh;
        }

        // The bench and tiller stand about the seat where the Karve's do, as a launched ship keeps the Karve's helm.
        private static void Helm(PartGeometry g, ShipModel model, PartRecord p) {
            float floor = model.FloorAt(p.Z);
            float seat = HelmSeat(model, p.Z);
            bool raised = seat > floor;
            if (raised) {
                HelmPlatform(g, model, p.Z, floor, seat);
            }
            MeshData dark = g.Mesh(MatKind.Dark);
            dark.Beam(new Vector3(-0.46f, seat + 0.23f, p.Z - 0.065f), new Vector3(0.46f, seat + 0.23f, p.Z - 0.065f), Vector3.up, 0.35f, 0.46f);
            Vector3 post = new Vector3(0.62f, seat + 1.12f, p.Z + 0.45f);
            dark.Beam(new Vector3(post.x, raised ? seat : floor, post.z), post, Vector3.forward, 0.14f, 0.14f);
            dark.Beam(post, new Vector3(0.3f, seat + 0.95f, p.Z + 0.12f), Vector3.up, 0.07f, 0.07f);
            g.Box(new Vector3(0, seat + 0.45f, p.Z), new Vector3(0.95f, 0.9f, 0.6f), Quaternion.identity, buildOnly: true);
        }

        // Where the seated helmsman's feet are: on the floor, or as high above it as the camera needs to look
        // over the whole hull behind them rather than into it, as it may be zoomed out past the stern. Posts and
        // carving narrower than a metre are let through.
        internal static float HelmSeat(ShipModel model, float z) {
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
        internal static (float zMin, float zMax, float halfWidth) HelmFootprint(ShipModel model, PartRecord helm) {
            float rise = HelmSeat(model, helm.Z) - model.FloorAt(helm.Z);
            if (rise <= 0f) {
                return (helm.Z - 0.3f, helm.Z + 0.6f, 0.65f);
            }
            return (helm.Z + PlatformBack, helm.Z + PlatformFront + Mathf.CeilToInt(rise / StairRise) * StairRun, PlatformHalfWidth);
        }

        // A raised deck for the helmsman, planked on posts, with stairs down to the floor ahead of it.
        private static void HelmPlatform(PartGeometry g, ShipModel model, float z, float floor, float seat) {
            MeshData wood = g.Mesh(MatKind.Wood);
            MeshData dark = g.Mesh(MatKind.Dark);
            float back = z + PlatformBack;
            float front = z + PlatformFront;
            float hw = PlatformHalfWidth;
            Boards(wood, back, front, new Row(-hw, hw, seat));
            foreach (float sx in Sides) {
                foreach (float pz in new[] { back + 0.07f, front - 0.07f }) {
                    dark.Beam(new Vector3(sx * (hw - 0.07f), model.FloorAt(pz) - 0.05f, pz), new Vector3(sx * (hw - 0.07f), seat - 0.06f, pz), Vector3.forward, 0.14f, 0.14f);
                }
                dark.Beam(new Vector3(sx * (hw - 0.03f), seat - 0.13f, back), new Vector3(sx * (hw - 0.03f), seat - 0.13f, front), Vector3.up, 0.06f, 0.14f);
            }
            g.Box(new Vector3(0f, (floor + seat) * 0.5f, (back + front) * 0.5f), new Vector3(hw * 2f, seat - floor, front - back), Quaternion.identity);

            int steps = Mathf.CeilToInt((seat - floor) / StairRise);
            float rise = (seat - floor) / steps;
            for (int i = 1; i < steps; i++) {
                float za = front + StairRun * (i - 1);
                Boards(wood, za, za + StairRun, new Row(-StairHalfWidth, StairHalfWidth, seat - rise * i));
            }
            float end = front + StairRun * steps;
            foreach (float sx in Sides) {
                dark.Beam(new Vector3(sx * (StairHalfWidth + 0.04f), seat - 0.1f, front), new Vector3(sx * (StairHalfWidth + 0.04f), model.FloorAt(end) + 0.08f, end), Vector3.up, 0.08f, 0.2f);
            }
            g.Slab(front, seat - rise * 0.5f, end, floor - rise * 0.5f, -StairHalfWidth, StairHalfWidth, 0.12f);
        }

        // On land, with no ship under it, a barrel stands on the ground.
        private static void Barrel(PartGeometry g, ShipModel model, PartRecord p) {
            const int sides = 12, rings = 6;
            float r = Stowage.BarrelRadius(p.Shape.Level);
            float h = Stowage.BarrelHeight(p.Shape.Level);
            Vector3 bottom = new Vector3(p.X, model.HasKeel ? Stowage.Floor(model, p.Def, p.Z) : 0f, p.Z);
            float RadiusAt(float t) => r * (0.84f + 0.16f * Mathf.Sin(Mathf.PI * t));

            MeshData wood = g.Mesh(MatKind.Wood);
            // Each stave is a deck board standing on end.
            for (int i = 0; i < sides; i++) {
                float shift = PlankShift(i + 200);
                int[,] v = new int[2, rings + 1];
                for (int s = 0; s < 2; s++) {
                    float a = (i + s) * Mathf.PI * 2f / sides;
                    for (int j = 0; j <= rings; j++) {
                        float t = j / (float)rings;
                        Vector3 point = bottom + new Vector3(Mathf.Cos(a) * RadiusAt(t), t * h, Mathf.Sin(a) * RadiusAt(t));
                        v[s, j] = wood.Add(point, StripUv(DeckStrip, t * h + shift, s));
                    }
                }
                float mid = (i + 0.5f) * Mathf.PI * 2f / sides;
                Vector3 outward = new Vector3(Mathf.Cos(mid), 0f, Mathf.Sin(mid));
                for (int j = 0; j < rings; j++) {
                    wood.Quad(v[0, j], v[1, j], v[1, j + 1], v[0, j + 1], outward);
                }
            }
            foreach (bool top in new[] { false, true }) {
                Vector3 center = bottom + Vector3.up * (top ? h : 0f);
                Vector3 outward = top ? Vector3.up : Vector3.down;
                int c = wood.Add(center, StripUv(DeckStrip, 0f, 0.5f));
                int[] edge = new int[sides + 1];
                for (int i = 0; i <= sides; i++) {
                    float a = i * Mathf.PI * 2f / sides;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * RadiusAt(top ? 1f : 0f);
                    edge[i] = wood.Add(center + d, StripUv(DeckStrip, d.x, 0.5f + 0.5f * d.z / r));
                }
                for (int i = 0; i < sides; i++) {
                    wood.Tri(c, edge[i], edge[i + 1], outward);
                }
            }
            MeshData dark = g.Mesh(MatKind.Dark);
            foreach (float t in new[] { 0.14f, 0.86f }) {
                dark.Cylinder(bottom + Vector3.up * (t * h - 0.04f), 0.08f, RadiusAt(t) + 0.015f, sides);
            }
            g.Box(bottom + Vector3.up * (h * 0.5f), new Vector3(r * 1.8f, h, r * 1.8f), Quaternion.identity);
        }

        // Planked sides between dark corner posts and rims, a boarded lid, and the tier's lashings or fittings. On
        // land, with no ship under it, a crate stands on the ground.
        private static void Crate(PartGeometry g, ShipModel model, PartRecord p) {
            const float post = 0.09f, lid = 0.05f, rim = 0.08f;
            float a = Stowage.CrateHalf(p.Shape.Level);
            float h = Stowage.CrateHeight(p.Shape.Level);
            float top = h + lid;
            Vector3 bottom = new Vector3(p.X, model.HasKeel ? Stowage.Floor(model, p.Def, p.Z) : 0f, p.Z);

            MeshData wood = g.Mesh(MatKind.Wood);
            int rows = Mathf.Max(3, Mathf.RoundToInt(h / 0.24f));
            for (int f = 0; f < Stowage.Faces.Length; f++) {
                Vector3 outward = Stowage.Faces[f];
                Vector3 along = Vector3.Cross(Vector3.up, outward);
                Vector3 corner = bottom + outward * a - along * a;
                for (int i = 0; i < rows; i++) {
                    Plank(wood, corner + Vector3.up * (h * i / rows), along, Vector3.up, 2f * a, h / rows, outward, PlankShift(300 + f * 16 + i));
                }
                Plank(wood, corner + Vector3.up * h, along, Vector3.up, 2f * a, lid, outward, PlankShift(380 + f));
            }
            int boards = Mathf.Max(3, Mathf.RoundToInt(2f * a / BoardWidth));
            for (int i = 0; i < boards; i++) {
                Plank(wood, bottom + new Vector3(-a + 2f * a * i / boards, top, -a), Vector3.forward, Vector3.right, 2f * a, 2f * a / boards, Vector3.up, PlankShift(400 + i));
            }

            MeshData dark = g.Mesh(MatKind.Dark);
            // The posts stand a little proud of the planks, so they hide the corners where the sides meet.
            float c = a - post * 0.5f + 0.015f;
            foreach (float sx in Sides) {
                foreach (float sz in Sides) {
                    dark.Beam(bottom + new Vector3(sx * c, 0f, sz * c), bottom + new Vector3(sx * c, top, sz * c), Vector3.forward, post, post);
                }
            }
            foreach (Vector3 outward in Stowage.Faces) {
                Vector3 along = Vector3.Cross(Vector3.up, outward);
                foreach (float y in new[] { rim * 0.5f, h - rim * 0.5f }) {
                    Vector3 mid = bottom + outward * (a + 0.01f) + Vector3.up * y;
                    dark.Beam(mid - along * (c - post * 0.5f), mid + along * (c - post * 0.5f), Vector3.up, 0.03f, rim);
                }
            }
            Fittings.Crate(g, p.Shape, bottom, a, h, top, c, post);
            g.Box(bottom + Vector3.up * (top * 0.5f), new Vector3(2f * a, top, 2f * a), Quaternion.identity);
        }

        // One plank face from `start`: `length` along `along` and `width` along `across`, which runs from its lower
        // edge to its upper one.
        private static void Plank(MeshData mesh, Vector3 start, Vector3 along, Vector3 across, float length, float width, Vector3 outward, float shift) {
            int v0 = mesh.Add(start, StripUv(DeckStrip, shift, 0f));
            int v1 = mesh.Add(start + along * length, StripUv(DeckStrip, shift + length, 0f));
            int v2 = mesh.Add(start + along * length + across * width, StripUv(DeckStrip, shift + length, 1f));
            int v3 = mesh.Add(start + across * width, StripUv(DeckStrip, shift, 1f));
            mesh.Quad(v0, v1, v2, v3, outward);
        }
    }
}
