using System.Collections.Generic;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // The bands, caps, shoes and studs a piece's reinforcement puts on its keel, stems, mast and rails, by the
    // piece's own tier: rope lashings for resin, then more and heavier metal. A tier's mast also has its own head,
    // crosstrees from the Plains on, and more shrouds.
    internal static class Fittings {
        internal enum Head : byte { None, Truck, Vane, Orb, Spike }

        private sealed class Style {
            public MatKind Bands = MatKind.Metal;
            public bool KeelStuds;
            public bool KeelShoe;
            public bool KeelStraps;
            public bool StemCap;
            public int StemBands;
            public bool StemInlay;
            public int MastBands;
            public Head MastHead;
            public bool Crosstrees;
            public int Shrouds = 1;
            public float RailStuds;
            public bool RailStrip;
        }

        private static readonly Style[] Styles = {
            new Style { Bands = MatKind.Rope, StemBands = 2, MastBands = 2 },
            new Style { KeelStuds = true, StemCap = true, MastBands = 1, MastHead = Head.Truck, Shrouds = 2, RailStuds = 0.035f },
            new Style { KeelShoe = true, StemCap = true, StemBands = 1, MastBands = 2, MastHead = Head.Truck, Shrouds = 2, RailStuds = 0.035f },
            new Style { KeelShoe = true, StemCap = true, StemBands = 2, MastBands = 2, MastHead = Head.Vane, Shrouds = 3, RailStuds = 0.05f },
            new Style { KeelShoe = true, KeelStraps = true, StemBands = 4, MastBands = 3, MastHead = Head.Truck, Crosstrees = true, Shrouds = 3, RailStrip = true },
            new Style { KeelShoe = true, StemInlay = true, MastBands = 2, MastHead = Head.Orb, Crosstrees = true, Shrouds = 3, RailStrip = true },
            new Style { KeelShoe = true, StemBands = 3, MastBands = 2, MastHead = Head.Spike, Crosstrees = true, Shrouds = 3, RailStrip = true },
            new Style { KeelShoe = true, StemCap = true, StemBands = 2, MastBands = 3, MastHead = Head.Vane, Crosstrees = true, Shrouds = 4, RailStrip = true },
        };

        // Texture coordinates in metres; ShipTextures sets how far one metal or rope tile reaches.
        private const float Uv = 1f;
        private const float ShoeHeight = 0.04f;

        private static Style Of(TierShape shape) => Styles[Mathf.Clamp(shape.Level, 0, Styles.Length - 1)];

        internal static void Keel(PartGeometry g, TierShape shape, float zMin, float zMax) {
            Style style = Of(shape);
            float k = shape.KeelSize;
            MeshData metal = g.Mesh(MatKind.Metal);
            if (style.KeelShoe) {
                metal.Beam(new Vector3(0, -k - ShoeHeight * 0.5f, zMin), new Vector3(0, -k - ShoeHeight * 0.5f, zMax), Vector3.up, k * 1.06f, ShoeHeight, Uv);
            }
            if (style.KeelStraps) {
                float bottom = style.KeelShoe ? -k - ShoeHeight : -k;
                foreach (float z in Spaced(zMin, zMax, 1.2f)) {
                    metal.Beam(new Vector3(0, bottom * 0.5f, z - 0.05f), new Vector3(0, bottom * 0.5f, z + 0.05f), Vector3.up, k + 0.04f, -bottom + 0.03f, Uv);
                }
            }
            if (style.KeelStuds) {
                foreach (float z in Spaced(zMin, zMax, 0.5f)) {
                    foreach (float sx in new[] { 1f, -1f }) {
                        Stud(metal, new Vector3(sx * (k * 0.5f + 0.01f), -k * 0.5f, z), 0.03f);
                    }
                }
            }
        }

        // The stem, eight-sided and `size` across its flats, runs straight up at z from `bottom` to `top`, where
        // the carving meets it.
        internal static void Stem(PartGeometry g, TierShape shape, float z, float dir, float bottom, float top, float size) {
            Style style = Of(shape);
            Vector3 axis = new Vector3(0f, 0f, z);
            if (style.StemCap) {
                Ring(g.Mesh(MatKind.Metal), axis + Vector3.up * (top - 0.3f), 0.3f, size + 0.05f);
            }
            float low = Mathf.Lerp(bottom, top, 0.4f);
            float high = top - (style.StemCap ? 0.45f : 0.15f);
            MeshData bands = g.Mesh(style.Bands);
            float bandLength = style.Bands == MatKind.Rope ? 0.14f : 0.1f;
            for (int i = 0; i < style.StemBands && high > low; i++) {
                float y = Mathf.Lerp(low, high, (i + 0.5f) / style.StemBands);
                Ring(bands, axis + Vector3.up * (y - bandLength * 0.5f), bandLength, size + 0.035f);
            }
            if (style.StemInlay) {
                float face = z + dir * (size * 0.5f + 0.004f);
                bands.Beam(new Vector3(0, low, face), new Vector3(0, top, face), Vector3.forward, size * 0.3f, 0.01f, Uv);
            }
        }

        // A band round the eight-sided stem, `size` across its flats.
        private static void Ring(MeshData mesh, Vector3 bottom, float height, float size) =>
            mesh.Cylinder(bottom, height, size * 0.5f / Mathf.Cos(Mathf.PI / 8f), 8, Uv, capped: true, phase: Mathf.PI / 8f);

        // A main mast carries its tier's head and crosstrees; a fore or mizzen mast a plain cap and one shroud a
        // side fewer.
        internal static Head MastHead(TierShape shape, bool main) {
            Head head = Of(shape).MastHead;
            return main || head == Head.None ? head : Head.Truck;
        }

        internal static bool Crosstrees(TierShape shape, bool main) => main && Of(shape).Crosstrees;

        // Lashed with rope rather than fitted with metal.
        internal static bool Roped(TierShape shape) => Of(shape).Bands == MatKind.Rope;

        internal static int Shrouds(TierShape shape, bool main) => Mathf.Max(1, Of(shape).Shrouds - (main ? 0 : 1));

        // Bands round a mast `height` tall standing at `foot`, which narrows from `radius` at the foot to `top`,
        // and its head.
        internal static void Mast(PartGeometry g, TierShape shape, bool main, Vector3 foot, float height, float radius, float top) {
            Style style = Of(shape);
            float[] at = { 0.12f, 0.88f, 0.5f };
            MeshData bands = g.Mesh(style.Bands);
            float bandHeight = style.Bands == MatKind.Rope ? 0.16f : 0.1f;
            for (int i = 0; i < style.MastBands && i < at.Length; i++) {
                bands.Cylinder(foot + Vector3.up * (at[i] * height - bandHeight * 0.5f), bandHeight, Mathf.Lerp(radius, top, at[i]) + 0.02f, 8, Uv, capped: true);
            }
            Vector3 head = foot + Vector3.up * height;
            float scale = height / 14f;
            switch (MastHead(shape, main)) {
                case Head.Truck:
                    g.Mesh(MatKind.Metal).Cylinder(head, 0.16f, top * 1.45f, 8, Uv, capped: true);
                    break;
                case Head.Vane:
                    g.Mesh(MatKind.Metal).Cylinder(head, 0.16f, top * 1.45f, 8, Uv, capped: true);
                    Vane(g.Mesh(MatKind.Metal), head + Vector3.up * 0.16f, scale);
                    break;
                case Head.Orb:
                    g.Mesh(style.Bands).Timber(new[] { head, head + Vector3.up * 0.22f * scale, head + Vector3.up * 0.55f * scale }, new[] { Vector3.forward, Vector3.forward, Vector3.forward },
                        new[] { top * 1.6f, 0.36f * scale, 0.03f }, Uv);
                    break;
                case Head.Spike:
                    g.Mesh(style.Bands).Timber(new[] { head, head + Vector3.up * 0.15f, head + Vector3.up * 1.1f * scale }, new[] { Vector3.forward, Vector3.forward, Vector3.forward },
                        new[] { top * 2.6f, top * 2.2f, 0.03f }, Uv);
                    break;
            }
        }

        // A weather vane on a spindle above the masthead: a quarter-round plate flying aft, as on the vanes of
        // Viking ships.
        private static void Vane(MeshData metal, Vector3 bottom, float scale) {
            float spindle = 0.75f * scale;
            float radius = 0.5f * scale;
            metal.Rod(bottom, bottom + Vector3.up * spindle, 0.025f * scale + 0.01f, 6, Uv);
            Vector3 corner = bottom + Vector3.up * (spindle - radius - 0.05f * scale);
            const int arc = 6;
            foreach (float side in new[] { 1f, -1f }) {
                Vector3 offset = Vector3.right * side * 0.006f;
                int c = metal.Add(corner + offset, Vector2.zero);
                int previous = -1;
                for (int i = 0; i <= arc; i++) {
                    float a = i * Mathf.PI * 0.5f / arc;
                    Vector3 p = corner + offset + new Vector3(0f, Mathf.Cos(a), -Mathf.Sin(a)) * radius;
                    int v = metal.Add(p, new Vector2(p.z, p.y));
                    if (previous >= 0) {
                        metal.Tri(c, previous, v, Vector3.right * side);
                    }
                    previous = v;
                }
            }
        }

        // A bar across the mast `size` thick at `at`, reaching `reach` out on either side, with a short trestle
        // fore and aft under it, which spread the shrouds.
        internal static void Crosstrees(PartGeometry g, Vector3 at, float reach, float size) {
            MeshData dark = g.Mesh(MatKind.Dark);
            dark.Beam(at - Vector3.right * reach, at + Vector3.right * reach, Vector3.up, size, size * 0.8f, Uv);
            foreach (float side in new[] { 1f, -1f }) {
                Vector3 trestle = at + new Vector3(side * size * 1.1f, -size * 0.8f, 0f);
                dark.Beam(trestle - Vector3.forward * size * 2.5f, trestle + Vector3.forward * size * 2.5f, Vector3.up, size * 0.7f, size * 0.8f, Uv);
            }
        }

        // Where a shroud meets the side: a metal plate down the outside of the top edge, or a wooden cleat on a
        // ship without metal.
        internal static void ShroudFoot(PartGeometry g, TierShape shape, Vector3 at, float side) {
            Style style = Of(shape);
            if (style.Bands == MatKind.Rope) {
                g.Mesh(MatKind.Dark).Beam(at + new Vector3(side * 0.03f, -0.12f, -0.09f), at + new Vector3(side * 0.03f, -0.12f, 0.09f), Vector3.up, 0.06f, 0.06f, Uv);
                return;
            }
            g.Mesh(style.Bands).Beam(at + new Vector3(side * 0.02f, -0.35f, 0f), at + new Vector3(side * 0.02f, 0.03f, 0f), Vector3.right, 0.07f, 0.02f, Uv);
        }

        // Caps on the ends of a yard of `size` from a to b, for a tier with metal.
        internal static void YardCaps(PartGeometry g, TierShape shape, Vector3 a, Vector3 b, float size) {
            Style style = Of(shape);
            if (style.Bands == MatKind.Rope) {
                return;
            }
            Vector3 along = (b - a).normalized * Mathf.Max(0.1f, size * 1.2f);
            g.Mesh(style.Bands).Rod(a, a + along, size * 0.36f, 8, Uv);
            g.Mesh(style.Bands).Rod(b - along, b, size * 0.36f, 8, Uv);
        }

        // Along a rail whose top runs through `tops` (x the half-width, y the height of its middle) at `zs`.
        internal static void Rail(PartGeometry g, TierShape shape, List<float> zs, List<Vector2> tops, float halfWidth) {
            Style style = Of(shape);
            foreach (float sx in new[] { 1f, -1f }) {
                for (int j = 0; j + 1 < zs.Count; j++) {
                    Vector2 a = tops[j];
                    Vector2 b = tops[j + 1];
                    if (style.RailStuds > 0f) {
                        Vector2 m = (a + b) * 0.5f;
                        Stud(g.Mesh(MatKind.Metal), new Vector3(sx * (m.x + halfWidth + style.RailStuds * 0.3f), m.y, (zs[j] + zs[j + 1]) * 0.5f), style.RailStuds);
                    }
                    if (style.RailStrip) {
                        float face = halfWidth + 0.006f;
                        g.Mesh(style.Bands).Beam(new Vector3(sx * (a.x + face), a.y, zs[j]), new Vector3(sx * (b.x + face), b.y, zs[j + 1]), Vector3.up, 0.012f, 0.035f, Uv);
                    }
                }
            }
        }

        // A crate `half` across and `height` to its lid (`top` with it), whose corner posts of `post` stand at
        // `corner` from its middle: rope lashed over the lid on a ship without metal; otherwise metal caps on the
        // posts and as many bands round the sides as the tier's stem has, up to two.
        internal static void Crate(PartGeometry g, TierShape shape, Vector3 bottom, float half, float height, float top, float corner, float post) {
            Style style = Of(shape);
            int bands = Mathf.Min(2, style.StemBands + (style.StemInlay ? 1 : 0));
            if (style.Bands == MatKind.Rope) {
                MeshData rope = g.Mesh(MatKind.Rope);
                const float thick = 0.04f;
                float side = half + 0.035f;
                float over = bottom.y + top + thick * 0.5f;
                for (int i = 0; i < bands; i++) {
                    float z = bottom.z + half * ((i + 0.5f) / bands * 2f - 1f);
                    foreach (float sx in new[] { 1f, -1f }) {
                        rope.Beam(new Vector3(bottom.x + sx * side, bottom.y + 0.03f, z), new Vector3(bottom.x + sx * side, over + thick * 0.5f, z), Vector3.forward, thick, thick, Uv);
                    }
                    rope.Beam(new Vector3(bottom.x - side - thick * 0.5f, over, z), new Vector3(bottom.x + side + thick * 0.5f, over, z), Vector3.up, thick, thick, Uv);
                }
                return;
            }
            MeshData metal = g.Mesh(MatKind.Metal);
            const float cap = 0.12f;
            foreach (float sx in new[] { 1f, -1f }) {
                foreach (float sz in new[] { 1f, -1f }) {
                    foreach (float y in new[] { 0f, top - cap }) {
                        Vector3 at = bottom + new Vector3(sx * corner, y, sz * corner);
                        metal.Beam(at, at + Vector3.up * cap, Vector3.forward, post + 0.024f, post + 0.024f, Uv);
                    }
                }
            }
            MeshData band = g.Mesh(style.Bands);
            float reach = half + 0.03f;
            for (int i = 0; i < bands; i++) {
                Vector3 mid = bottom + Vector3.up * (height * (i + 1f) / (bands + 1f));
                foreach (Vector3 outward in Stowage.Faces) {
                    Vector3 along = Vector3.Cross(Vector3.up, outward);
                    band.Beam(mid + outward * reach - along * (reach + 0.01f), mid + outward * reach + along * (reach + 0.01f), Vector3.up, 0.02f, 0.06f, Uv);
                }
            }
        }

        private static void Stud(MeshData mesh, Vector3 center, float size) {
            mesh.Beam(center - Vector3.right * size * 0.5f, center + Vector3.right * size * 0.5f, Vector3.up, size, size, Uv);
        }

        // Points about `spacing` apart, none at the ends, so neighbouring pieces do not double up at their joint.
        private static IEnumerable<float> Spaced(float zMin, float zMax, float spacing) {
            int n = Mathf.Max(1, Mathf.RoundToInt((zMax - zMin) / spacing));
            for (int i = 0; i < n; i++) {
                yield return Mathf.Lerp(zMin, zMax, (i + 0.5f) / n);
            }
        }
    }
}
