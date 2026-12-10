using Shipbuilder.modules.Geometry;
using System.Collections.Generic;
using UnityEngine;

namespace Shipbuilder.modules.Slipways {

    // What the two slipways look like. A ship rests on keel blocks on a cradle of crossbeams, which lies on two
    // ways along the slipway and on down a ramp past its water end, the way a launched ship slides. The slipway
    // stands on the ground at its origin; its stakes, legs and footings reach down so that it still stands where
    // the shore falls away to the water.
    internal static class SlipwayGeometry {
        internal const float RampSlope = 12f;
        // Texture units to a metre of stone: the stone texture is 2 m of wall.
        private const float StoneUv = 0.5f;
        // Keel blocks stop this far under the keel's top, so even the deepest keel and its shoe sit on them.
        private const float UnderKeel = 0.2f;

        internal static PartGeometry Build(Slipway slipway, bool great) => great ? Great(slipway) : Small(slipway);

        // The tier whose textures each part of a slipway takes: the small one is Meadows wood throughout; the
        // Great Slipway is core wood bound with iron.
        internal static int Level(MatKind kind, bool great) => great == false ? 0 : kind == MatKind.Metal ? 2 : 3;

        // How far past the water end the ways run on down the ramp.
        internal static float RampLength(Slipway slipway) => slipway.Length > 20f ? 9f : 5f;

        // Wood throughout: log sleepers staked into the ground, two ways on them and a cradle of crossbeams and
        // keel blocks on the ways.
        private static PartGeometry Small(Slipway slipway) {
            PartGeometry g = new PartGeometry { Wood = new Color(0.69f, 0.53f, 0.31f) };
            MeshData timber = g.Mesh(MatKind.Timber);
            MeshData dark = g.Mesh(MatKind.Dark);
            float half = slipway.Length * 0.5f;
            const float wayX = 0.9f, wayW = 0.3f, wayH = 0.28f, logY = 0.15f, logR = 0.15f;
            float wayBottom = logY + logR * 0.8f;
            float wayTop = wayBottom + wayH;

            for (float z = -half + 0.5f; z < half; z += 2f) {
                dark.Rod(new Vector3(-1.7f, logY, z), new Vector3(1.7f, logY, z), logR);
                g.Box(new Vector3(0f, logY, z), new Vector3(3.4f, logR * 2f, logR * 2f), Quaternion.identity);
                foreach (float x in new[] { -1.45f, 1.45f }) {
                    dark.Beam(new Vector3(x, logY + 0.12f, z + logR + 0.08f), new Vector3(x, -2.5f, z + logR + 0.08f), Vector3.forward, 0.14f, 0.14f);
                }
            }
            Ways(g, timber, dark, slipway, wayX, wayW, wayH, wayTop, RampLength(slipway), null);
            Cradle(g, timber, slipway, 2f, 2.8f, 0.26f, 0.22f, wayTop, null);
            return g;
        }

        // A stone bed with buttressed sides and a stone ramp into the water, heavy ways bolted to it with iron,
        // and a cradle braced along both sides.
        private static PartGeometry Great(Slipway slipway) {
            PartGeometry g = new PartGeometry { Wood = new Color(0.55f, 0.42f, 0.30f), Metal = new Color(0.62f, 0.62f, 0.64f) };
            MeshData timber = g.Mesh(MatKind.Timber);
            MeshData dark = g.Mesh(MatKind.Dark);
            MeshData metal = g.Mesh(MatKind.Metal);
            MeshData stone = g.Mesh(MatKind.Stone);
            float half = slipway.Length * 0.5f;
            float ramp = RampLength(slipway);
            const float bedX = 2.4f, capX = 2.6f, bedTop = 0.35f, capTop = 0.55f, footing = -2f;

            Block(g, stone, new Vector3(0f, (footing + bedTop) * 0.5f, 0f), new Vector3(bedX * 2f, bedTop - footing, slipway.Length), Quaternion.identity);
            Block(g, stone, new Vector3(0f, (bedTop + capTop) * 0.5f, 0f), new Vector3(capX * 2f, capTop - bedTop, slipway.Length), Quaternion.identity);
            for (float z = -half + 1.5f; z < half; z += 6f) {
                foreach (float sx in new[] { -1f, 1f }) {
                    Block(g, stone, new Vector3(sx * (capX + 0.3f), (footing * 0.5f + capTop) * 0.5f, z), new Vector3(0.6f, capTop - footing * 0.5f, 1f), Quaternion.identity);
                }
            }
            // The ramp carries the bed on down at the ways' slope, as deep under its top as the bed.
            Quaternion tilt = Quaternion.Euler(RampSlope, 0f, 0f);
            Vector3 down = tilt * Vector3.forward;
            Vector3 normal = tilt * Vector3.up;
            Vector3 start = new Vector3(0f, capTop, half - 0.05f);
            Block(g, stone, start + down * (ramp * 0.5f) - normal * ((capTop - footing) * 0.5f), new Vector3(capX * 2f, capTop - footing, ramp), tilt);

            const float wayX = 1.5f, wayW = 0.45f, wayH = 0.35f;
            float wayTop = capTop + wayH;
            Ways(g, timber, dark, slipway, wayX, wayW, wayH, wayTop, ramp, metal);
            float crossTop = Cradle(g, timber, slipway, 3f, 4.6f, 0.4f, 0.25f, wayTop, metal);

            // Stringers along both sides of the cradle, each braced down to the stone lip between crossbeams.
            const float stringerX = 2.2f, stringerH = 0.2f;
            foreach (float sx in new[] { -1f, 1f }) {
                timber.Beam(new Vector3(sx * stringerX, crossTop + stringerH * 0.5f, -half), new Vector3(sx * stringerX, crossTop + stringerH * 0.5f, half), Vector3.up, 0.22f, stringerH);
                g.Box(new Vector3(sx * stringerX, crossTop + stringerH * 0.5f, 0f), new Vector3(0.22f, stringerH, slipway.Length), Quaternion.identity);
                for (float z = -half + 1.5f; z + 3f < half; z += 3f) {
                    foreach ((float from, float to) in new[] { (z + 0.3f, z + 1.5f), (z + 2.7f, z + 1.5f) }) {
                        dark.Beam(new Vector3(sx * (stringerX + 0.05f), capTop, from), new Vector3(sx * (stringerX + 0.05f), crossTop, to), new Vector3(sx, 0f, 0f), 0.18f, 0.16f);
                    }
                }
            }
            // Mooring posts at the water end.
            foreach (float sx in new[] { -1f, 1f }) {
                Vector3 foot = new Vector3(sx * (capX + 0.6f), footing * 0.5f, half - 0.6f);
                dark.Cylinder(foot, 1.6f - footing * 0.5f, 0.22f, 8, 0.5f, capped: true);
                metal.Cylinder(foot + Vector3.up * (1.2f - footing * 0.5f), 0.1f, 0.24f, 8, 1f, capped: true);
                g.Box(foot + Vector3.up * ((1.6f - footing * 0.5f) * 0.5f), new Vector3(0.44f, 1.6f - footing * 0.5f, 0.44f), Quaternion.identity);
            }
            return g;
        }

        // The two ways along the slipway and on down the ramp past its water end, with legs under the ramp. With
        // `straps`, iron straps bind them down every three metres.
        private static void Ways(PartGeometry g, MeshData timber, MeshData dark, Slipway slipway, float wayX, float wayW, float wayH, float wayTop, float ramp, MeshData straps) {
            float half = slipway.Length * 0.5f;
            float y = wayTop - wayH * 0.5f;
            Quaternion tilt = Quaternion.Euler(RampSlope, 0f, 0f);
            Vector3 down = tilt * Vector3.forward;
            foreach (float x in new[] { -wayX, wayX }) {
                timber.Beam(new Vector3(x, y, -half), new Vector3(x, y, half), Vector3.up, wayW, wayH);
                g.Box(new Vector3(x, y, 0f), new Vector3(wayW, wayH, slipway.Length), Quaternion.identity);
                Vector3 top = new Vector3(x, y, half - wayH * 0.5f);
                timber.Beam(top, top + down * ramp, tilt * Vector3.up, wayW, wayH);
                g.Box(top + down * (ramp * 0.5f), new Vector3(wayW, wayH, ramp), tilt);
                if (straps == null) {
                    foreach (float along in new[] { ramp * 0.45f, ramp - 0.3f }) {
                        Vector3 at = top + down * along;
                        dark.Beam(at - Vector3.up * (wayH * 0.5f), new Vector3(x, -2.5f, at.z), Vector3.forward, 0.18f, 0.18f);
                    }
                    continue;
                }
                for (float z = -half + 0.75f; z < half; z += 3f) {
                    Strap(straps, new Vector3(x, wayTop, z), Vector3.right, wayW, wayH);
                }
            }
        }

        // An iron strap over a beam `width` across along `across`, whose top middle is at `top`: over its top and
        // down both its sides, bolted at the top.
        private static void Strap(MeshData metal, Vector3 top, Vector3 across, float width, float height) {
            const float thick = 0.03f, wide = 0.12f;
            Vector3 reach = across * (width * 0.5f + thick);
            metal.Beam(top - reach + Vector3.up * (thick * 0.5f), top + reach + Vector3.up * (thick * 0.5f), Vector3.up, wide, thick, 1f);
            foreach (float s in new[] { -1f, 1f }) {
                Vector3 side = top + across * (s * (width * 0.5f + thick * 0.5f));
                metal.Beam(side, side - Vector3.up * height, across, wide, thick, 1f);
            }
            metal.Beam(top + Vector3.up * thick, top + Vector3.up * (thick + 0.03f), Vector3.Cross(across, Vector3.up), 0.06f, 0.06f, 1f);
        }

        // Crossbeams `spacing` apart across the ways, each with a keel block at the keel's height; the last stands
        // right at the water end, where a launched ship tips onto the ramp. Returns the crossbeams' top.
        private static float Cradle(PartGeometry g, MeshData timber, Slipway slipway, float spacing, float span, float wide, float high, float wayTop, MeshData metal) {
            float half = slipway.Length * 0.5f;
            float top = wayTop + high;
            float blockTop = slipway.KeelTop - UnderKeel;
            float edge = half - wide * 0.5f - 0.05f;
            List<float> at = new List<float>();
            for (float z = -half + spacing * 0.5f; z < edge - spacing * 0.5f; z += spacing) {
                at.Add(z);
            }
            at.Add(edge);
            foreach (float z in at) {
                timber.Beam(new Vector3(-span * 0.5f, wayTop + high * 0.5f, z), new Vector3(span * 0.5f, wayTop + high * 0.5f, z), Vector3.up, wide, high);
                g.Box(new Vector3(0f, wayTop + high * 0.5f, z), new Vector3(span, high, wide), Quaternion.identity);
                if (blockTop > top + 0.02f) {
                    timber.Beam(new Vector3(0f, (top + blockTop) * 0.5f, z - wide * 0.7f), new Vector3(0f, (top + blockTop) * 0.5f, z + wide * 0.7f), Vector3.up, 0.36f, blockTop - top);
                    g.Box(new Vector3(0f, (top + blockTop) * 0.5f, z), new Vector3(0.36f, blockTop - top, wide * 1.4f), Quaternion.identity);
                }
                if (metal != null) {
                    metal.Beam(new Vector3(0f, blockTop + 0.01f, z - wide * 0.7f), new Vector3(0f, blockTop + 0.01f, z + wide * 0.7f), Vector3.up, 0.38f, 0.02f, 1f);
                    foreach (float sx in new[] { -1f, 1f }) {
                        Strap(metal, new Vector3(sx * (span * 0.5f - 0.3f), top, z), Vector3.forward, wide, high);
                    }
                }
            }
            return top;
        }

        // A stone box with every face mapped at StoneUv, so it shows stones of one size on every face, its courses
        // level on the sides.
        private static void Block(PartGeometry g, MeshData mesh, Vector3 center, Vector3 size, Quaternion rotation) {
            g.Box(center, size, rotation);
            Vector3 h = size * 0.5f;
            Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };
            float[] extent = { h.x, h.y, h.z };
            for (int a = 0; a < 3; a++) {
                // u along the face's level edge and v up it; on the top and bottom, u across and v along.
                int b = a == 0 ? 2 : 0, c = a == 1 ? 2 : 1;
                foreach (float s in new[] { -1f, 1f }) {
                    Vector3 n = axes[a] * s;
                    Vector3 face = axes[a] * (s * extent[a]);
                    Vector3 eb = axes[b] * extent[b];
                    Vector3 ec = axes[c] * extent[c];
                    float ub = extent[b] * 2f * StoneUv;
                    float uc = extent[c] * 2f * StoneUv;
                    int v0 = mesh.Add(center + rotation * (face - eb - ec), new Vector2(0f, 0f));
                    int v1 = mesh.Add(center + rotation * (face + eb - ec), new Vector2(ub, 0f));
                    int v2 = mesh.Add(center + rotation * (face + eb + ec), new Vector2(ub, uc));
                    int v3 = mesh.Add(center + rotation * (face - eb + ec), new Vector2(0f, uc));
                    mesh.Quad(v0, v1, v2, v3, rotation * n);
                }
            }
        }
    }
}
