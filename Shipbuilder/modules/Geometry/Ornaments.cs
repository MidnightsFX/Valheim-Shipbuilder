using System.Collections.Generic;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // The bow's and stern's stem and the carving on it: the stem runs from the keel's end up the hull's outline
    // and the tip to the top edge, as thick as the carving's neck all the way, and the tier's carving grows out
    // of it, as tall as a share of the edge's height so that a bigger ship of the same tier carries a bigger one.
    internal static class Ornaments {
        // The bow carving's height over the top edge, as a share of the edge's height at the tip, by tier; a
        // stern's is three quarters of that.
        private static readonly float[] BowHeight = { 0.3f, 0.3f, 0.3f, 0.4f, 0.43f, 0.46f, 0.5f, 0.52f };
        private const float SternShare = 0.75f;
        // The stem is never thinner than this many keels.
        private const float StemKeels = 2f;
        // A carving whose neck comes out thinner than that is widened towards it, up to this much.
        private const float MaxWiden = 1.6f;

        // The post of a bow or stern above the top edge and the carving it carries.
        internal struct Post {
            // On the top edge at the tip, where the carving's neck is cut.
            public Vector3 Foot;
            // The stem's size across its flats.
            public float Stem;
            // How far below the foot the neck draws in or flares out to the stem.
            public float Skirt;
            public float Height;
            // The neck's size at the foot, across and fore and aft.
            public float Width;
            public float Depth;
            public float Widen;
            public bool Carved;

            public Vector3 Top => Foot + Vector3.up * Height;
        }

        internal static Post Of(ShipModel model, bool bow) {
            TierShape shape = (bow ? model.Bow : model.Stern).Shape;
            int level = Mathf.Clamp(shape.Level, 0, BowHeight.Length - 1);
            float endTop = HullMath.EndTop(model, bow);
            float k = shape.KeelSize;
            Post post = new Post {
                Foot = new Vector3(0f, endTop, bow ? model.BowTip : model.SternTip),
                Stem = StemKeels * k,
                Width = k,
                Depth = k,
                Widen = 1f,
                Carved = Carvings.Has(level, bow),
            };
            if (post.Carved) {
                post.Height = BowHeight[level] * endTop * (bow ? 1f : SternShare);
                Vector2 neck = Carvings.Neck(level, bow, post.Height);
                post.Widen = Mathf.Clamp(post.Stem / Mathf.Max(0.01f, Mathf.Max(neck.x, neck.y)), 1f, MaxWiden);
                post.Width = neck.x * post.Widen;
                post.Depth = neck.y * post.Widen;
                post.Stem = Mathf.Max(post.Stem, post.Width);
                // Long enough that the neck meets the stem gently, but leaving some of the stem's upright below it
                // for the tier's bands.
                float upright = endTop - HullMath.StemPoint(model, bow, 1f).y;
                post.Skirt = Mathf.Min(Mathf.Max(1.2f * Mathf.Abs(Mathf.Max(post.Width, post.Depth) - post.Stem), 0.5f * k), 0.6f * upright);
            }
            return post;
        }

        // The stem, the tier's bands where the carving's neck meets it, and the carving.
        internal static void Add(PartGeometry g, ShipModel model, TierShape shape, bool bow) {
            Post post = Of(model, bow);
            float dir = bow ? 1f : -1f;
            float k = shape.KeelSize;
            float joint = post.Foot.y - post.Skirt;

            // Along the hull's outline, (z, y): up from the keel's end to the tip, then straight up the tip.
            const int curve = 12, rise = 4;
            List<Vector2> line = new List<Vector2>();
            for (int i = 0; i <= curve; i++) {
                line.Add(HullMath.StemPoint(model, bow, i / (float)curve));
            }
            Vector2 tip = line[curve];
            for (int i = 1; i <= rise && joint > tip.y + 0.01f; i++) {
                line.Add(new Vector2(tip.x, Mathf.Lerp(tip.y, joint, i / (float)rise)));
            }
            List<Vector3> path = new List<Vector3>();
            List<Vector3> facing = new List<Vector3>();
            List<float> sizes = new List<float>();
            for (int i = 0; i < line.Count; i++) {
                Vector2 tangent = (line[Mathf.Min(i + 1, line.Count - 1)] - line[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 outward = new Vector3(0f, -dir * tangent.x, dir * tangent.y);
                // It meets the keel at the keel's size and centred where the keel is, under the hull; from a third
                // of the way along it is full size, centred on the hull's outline so the planks run into it.
                float grow = i <= curve ? Mathf.SmoothStep(0f, 1f, i / (curve * 0.35f)) : 1f;
                path.Add(new Vector3(0f, line[i].y, line[i].x) + outward * (0.5f * k * (1f - grow)));
                facing.Add(outward);
                sizes.Add(Mathf.Lerp(k, post.Stem, grow));
            }
            g.Mesh(MatKind.Timber).Timber(path, facing, sizes);
            Fittings.Stem(g, shape, post.Foot.z, dir, Mathf.Max(tip.y, joint - Mathf.Max(0.8f, post.Skirt)), joint, post.Stem);
            if (post.Carved) {
                Carvings.Add(g.Mesh(bow ? MatKind.ProwCarving : MatKind.SternCarving), shape.Level, bow, post.Foot, post.Height, dir, post.Widen, post.Skirt, post.Stem);
            }
        }

        // Where a player hanging on to the bow's carving stands: on the top edge just behind the post, facing
        // ahead, as on the longship and the Drakkar. The box is what they aim at to take hold: the carving's neck
        // and the skirt below it.
        internal static Vector3 HoldFast(ShipModel model, out Vector3 boxCenter, out Vector3 boxSize) {
            Post post = Of(model, true);
            float top = post.Foot.y + post.Height * 0.5f;
            float bottom = post.Foot.y - post.Skirt;
            boxCenter = new Vector3(0f, (bottom + top) * 0.5f, post.Foot.z);
            float depth = Mathf.Max(post.Depth, post.Stem);
            boxSize = new Vector3(Mathf.Max(post.Width, post.Stem) + 0.2f, top - bottom + 0.2f, depth + 0.3f);
            return new Vector3(0f, post.Foot.y + 0.05f, post.Foot.z - depth * 0.5f - 0.3f);
        }
    }
}
