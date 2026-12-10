using System.Collections.Generic;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    internal static class HullMath {
        // Points per half cross-section. Every section has the same count, so neighbouring sections loft into
        // quads whatever their shapes.
        internal const int SectionPoints = 9;

        private static readonly List<Vector2> fine = new List<Vector2>(16);

        // Half a cross-section (starboard, x >= 0) from the keel (0, 0) up to the top edge at height `top`:
        // a bottom rising at the deadrise angle to the chine, a side leaning out by the flare angle, and the
        // corner between them rounded by the bilge share. Fills the first SectionPoints of `points`.
        internal static void Profile(HullSection s, float top, Vector2[] points) {
            float b = Mathf.Max(0.1f, s.B);
            float d = Mathf.Max(0.1f, s.D);
            float tanDeadrise = Mathf.Tan(s.Deadrise * Mathf.Deg2Rad);
            float tanFlare = Mathf.Tan(s.Flare * Mathf.Deg2Rad);
            float chineX = Mathf.Clamp((b - d * tanFlare) / (1f - tanDeadrise * tanFlare), 0.1f * b, b);
            Vector2 chine = new Vector2(chineX, Mathf.Min(chineX * tanDeadrise, d * 0.8f));
            Vector2 tip = new Vector2(b + (top - d) * tanFlare, Mathf.Max(top, chine.y + 0.05f));

            fine.Clear();
            fine.Add(Vector2.zero);
            float radius = Mathf.Clamp01(s.Bilge) * 0.9f * Mathf.Min(chine.magnitude, (tip - chine).magnitude);
            if (radius > 0.01f) {
                Vector2 start = chine + (Vector2.zero - chine).normalized * radius;
                Vector2 end = chine + (tip - chine).normalized * radius;
                for (int i = 0; i <= 8; i++) {
                    float t = i / 8f;
                    fine.Add((1 - t) * (1 - t) * start + 2 * (1 - t) * t * chine + t * t * end);
                }
            } else {
                fine.Add(chine);
            }
            fine.Add(tip);
            Resample(fine, points);
        }

        private static void Resample(List<Vector2> line, Vector2[] points) {
            float total = 0f;
            for (int i = 1; i < line.Count; i++) {
                total += (line[i] - line[i - 1]).magnitude;
            }
            int segment = 1;
            float walked = 0f;
            for (int k = 0; k < SectionPoints; k++) {
                float target = total * k / (SectionPoints - 1);
                while (segment < line.Count - 1 && walked + (line[segment] - line[segment - 1]).magnitude < target) {
                    walked += (line[segment] - line[segment - 1]).magnitude;
                    segment++;
                }
                float length = (line[segment] - line[segment - 1]).magnitude;
                float t = length < 1e-5f ? 0f : Mathf.Clamp01((target - walked) / length);
                points[k] = Vector2.Lerp(line[segment - 1], line[segment], t);
            }
        }

        // The side carried on `height` above `tip` at the section's flare, as an upper strake does, so the side
        // runs on without a bend.
        internal static Vector2 Above(HullSection s, Vector2 tip, float height) {
            return tip + new Vector2(Mathf.Tan(s.Flare * Mathf.Deg2Rad) * height, height);
        }

        internal static float WidthAt(Vector2[] points, float y) {
            if (y <= points[0].y) {
                return points[0].x;
            }
            for (int i = 1; i < points.Length; i++) {
                if (y <= points[i].y) {
                    float dy = points[i].y - points[i - 1].y;
                    float t = dy < 1e-5f ? 1f : (y - points[i - 1].y) / dy;
                    return Mathf.Lerp(points[i - 1].x, points[i].x, t);
                }
            }
            return points[points.Length - 1].x;
        }

        // Area of the whole section (both sides) below height y.
        internal static float AreaBelow(Vector2[] points, float y) {
            float area = 0f;
            for (int i = 1; i < points.Length; i++) {
                Vector2 a = points[i - 1];
                Vector2 b = points[i];
                if (a.y >= y) {
                    break;
                }
                if (b.y > y) {
                    float t = (y - a.y) / (b.y - a.y);
                    b = Vector2.Lerp(a, b, t);
                }
                area += (a.x + b.x) * 0.5f * (b.y - a.y);
            }
            return 2f * area;
        }

        internal static float Perimeter(Vector2[] points) {
            float length = 0f;
            for (int i = 1; i < points.Length; i++) {
                length += (points[i] - points[i - 1]).magnitude;
            }
            return 2f * length;
        }

        // The bow (or stern) at v, 0 at the keel's end and 1 at the tip: the section at the keel's end narrows
        // to the stem while its bottom curves up and its top keeps rising. An upper strake at the keel's end
        // carries on up the bow too. `points` holds the model's OutlinePoints. Returns the section's z.
        internal static float EndSection(ShipModel model, bool bow, float v, Vector2[] points) {
            TierShape shape = (bow ? model.Bow : model.Stern).Shape;
            float length = bow ? shape.BowLength : shape.SternLength;
            float z0 = bow ? model.KeelMax : model.KeelMin;
            float top0 = model.Top(z0);
            model.Outline(z0, points);

            float width = bow ? Mathf.Sqrt(Mathf.Max(0f, 1f - v * v)) : Mathf.Sqrt(Mathf.Max(0f, 1f - v * v * v));
            float bottom = model.Gunwale(z0) * 0.8f * Mathf.Pow(v, bow ? 2f : 2.5f);
            float top = top0 + EndRise(shape, bow) * Mathf.Pow(v, 1.5f);
            for (int i = 0; i < points.Length; i++) {
                points[i] = new Vector2(points[i].x * width, bottom + points[i].y / top0 * (top - bottom));
            }
            return z0 + (bow ? v : -v) * length;
        }

        internal static Vector2 StemPoint(ShipModel model, bool bow, float v) {
            TierShape shape = (bow ? model.Bow : model.Stern).Shape;
            float length = bow ? shape.BowLength : shape.SternLength;
            float z0 = bow ? model.KeelMax : model.KeelMin;
            float top0 = model.Gunwale(z0);
            float bottom = top0 * 0.8f * Mathf.Pow(v, bow ? 2f : 2.5f);
            return new Vector2(z0 + (bow ? v : -v) * length, bottom);
        }

        internal static float EndTop(ShipModel model, bool bow) {
            TierShape shape = (bow ? model.Bow : model.Stern).Shape;
            float z0 = bow ? model.KeelMax : model.KeelMin;
            return model.Top(z0) + EndRise(shape, bow);
        }

        // How far the top edge rises along the bow or stern, on top of what it rose along the keel: the bow
        // reaches the tier's whole sheer rise, the stern a little less.
        private static float EndRise(TierShape shape, bool bow) => Mathf.Max(0.15f, shape.SheerRise) * (1f - ShipModel.KeelSheer) * (bow ? 1f : 0.7f);

        // The floor in the bow or stern at v carries on from the floor at the keel's end and, as the main floor
        // does, rises with the top edge as much as the hull is tall, though never steeper than a stair.
        internal static float EndFloor(ShipModel model, bool bow, float v) {
            TierShape shape = (bow ? model.Bow : model.Stern).Shape;
            float z0 = bow ? model.KeelMax : model.KeelMin;
            float length = bow ? shape.BowLength : shape.SternLength;
            float rise = ShipModel.Tallness(model.DepthAt(z0)) * EndRise(shape, bow) * Mathf.Pow(v, 1.5f);
            return model.FloorAt(z0) + Mathf.Min(rise, 0.6f * v * length);
        }

        // The top edge of the bow or stern at v, and its half-width there.
        internal static Vector2 EndEdge(ShipModel model, bool bow, float v) {
            Vector2[] ring = new Vector2[model.OutlinePoints];
            EndSection(model, bow, v, ring);
            return ring[ring.Length - 1];
        }
    }
}
