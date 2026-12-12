using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Shipbuilder.modules.Parts;
using UnityEngine.Rendering;

namespace Shipbuilder.modules.Geometry {

    // Trim is the pale gunwale cap; Timber is the bow's and stern's stem, in
    // the ship's own wood colour like the carvings it carries; Stone is the Great Slipway's bed; Flame and Wisp
    // are what burns in a lantern and glows in a mist light; SailPattern is the second colour of a sail's look.
    internal enum MatKind : byte { Wood, Dark, Sail, Metal, Rope, ProwCarving, SternCarving, Trim, Timber, Stone, Flame, Wisp, SailPattern, Ceramic }

    // A box collider in the model frame. BuildOnly boxes exist on the slipway, to aim at and stand on, but not
    // in a launched ship, whose hull already covers them.
    internal struct BoxShape {
        public Vector3 Center;
        public Vector3 Size;
        public Quaternion Rotation;
        public bool BuildOnly;
    }

    internal sealed class MeshData {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<Vector2> Uvs = new List<Vector2>();
        public readonly List<int> Triangles = new List<int>();
        // Left empty, normals are worked out from the faces; a mesh copied from the game keeps its own.
        public readonly List<Vector3> Normals = new List<Vector3>();

        public bool Empty => Triangles.Count == 0;

        public int Add(Vector3 v, Vector2 uv) {
            Vertices.Add(v);
            Uvs.Add(uv);
            return Vertices.Count - 1;
        }

        // Adds the quad a-b-c-d (in order around its edge) so that its front faces `outward`.
        public void Quad(int a, int b, int c, int d, Vector3 outward) {
            // From its diagonals, as either half alone may have shrunk to a line that faces anywhere.
            Vector3 normal = Vector3.Cross(Vertices[c] - Vertices[a], Vertices[d] - Vertices[b]);
            if (Vector3.Dot(normal, outward) >= 0f) {
                Triangles.Add(a); Triangles.Add(b); Triangles.Add(c);
                Triangles.Add(a); Triangles.Add(c); Triangles.Add(d);
            } else {
                Triangles.Add(a); Triangles.Add(c); Triangles.Add(b);
                Triangles.Add(a); Triangles.Add(d); Triangles.Add(c);
            }
        }

        public void Tri(int a, int b, int c, Vector3 outward) {
            Vector3 normal = Vector3.Cross(Vertices[b] - Vertices[a], Vertices[c] - Vertices[a]);
            Triangles.Add(a);
            if (Vector3.Dot(normal, outward) >= 0f) {
                Triangles.Add(b); Triangles.Add(c);
            } else {
                Triangles.Add(c); Triangles.Add(b);
            }
        }

        // A rectangular beam from a to b, w across and h along `upHint` (made perpendicular to the beam).
        public void Beam(Vector3 a, Vector3 b, Vector3 upHint, float w, float h, float uvScale = 0.5f) {
            Vector3 dir = b - a;
            float length = dir.magnitude;
            if (length < 1e-4f) {
                return;
            }
            dir /= length;
            Vector3 side = Vector3.Cross(upHint, dir);
            if (side.sqrMagnitude < 1e-6f) {
                side = Vector3.Cross(Vector3.forward, dir);
                if (side.sqrMagnitude < 1e-6f) {
                    side = Vector3.Cross(Vector3.right, dir);
                }
            }
            side = side.normalized * (w * 0.5f);
            Vector3 up = Vector3.Cross(dir, side).normalized * (h * 0.5f);
            Vector3[] corners = { -side - up, side - up, side + up, -side + up };
            float u = length * uvScale;
            for (int i = 0; i < 4; i++) {
                Vector3 c0 = corners[i];
                Vector3 c1 = corners[(i + 1) % 4];
                Vector3 outward = (c0 + c1).normalized;
                int v0 = Add(a + c0, new Vector2(0, 0));
                int v1 = Add(a + c1, new Vector2(0, w * uvScale));
                int v2 = Add(b + c1, new Vector2(u, w * uvScale));
                int v3 = Add(b + c0, new Vector2(u, 0));
                Quad(v0, v1, v2, v3, outward);
            }
            Cap(a, corners, -dir, w * uvScale, h * uvScale);
            Cap(b, corners, dir, w * uvScale, h * uvScale);
        }

        private void Cap(Vector3 at, Vector3[] corners, Vector3 outward, float uw, float uh) {
            int c0 = Add(at + corners[0], new Vector2(0, 0));
            int c1 = Add(at + corners[1], new Vector2(uw, 0));
            int c2 = Add(at + corners[2], new Vector2(uw, uh));
            int c3 = Add(at + corners[3], new Vector2(0, uh));
            Quad(c0, c1, c2, c3, outward);
        }

        // `phase` turns the sides: half a side's angle puts flat faces rather than corners across and fore and aft.
        public void Cylinder(Vector3 bottom, float height, float radius, int sides = 8, float uvScale = 0.5f, bool capped = false, float phase = 0f) {
            for (int i = 0; i < sides; i++) {
                float a0 = phase + i * Mathf.PI * 2f / sides;
                float a1 = phase + (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * radius;
                Vector3 d1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * radius;
                // u runs up the cylinder, so wood grain runs along a mast rather than round it.
                float around0 = i * radius * 2f * Mathf.PI / sides * uvScale;
                float around1 = around0 + radius * 2f * Mathf.PI / sides * uvScale;
                int v0 = Add(bottom + d0, new Vector2(0, around0));
                int v1 = Add(bottom + d1, new Vector2(0, around1));
                int v2 = Add(bottom + d1 + Vector3.up * height, new Vector2(height * uvScale, around1));
                int v3 = Add(bottom + d0 + Vector3.up * height, new Vector2(height * uvScale, around0));
                Quad(v0, v1, v2, v3, d0 + d1);
            }
            if (capped) {
                foreach (bool top in new[] { false, true }) {
                    Vector3 center = bottom + Vector3.up * (top ? height : 0f);
                    int c = Add(center, Vector2.zero);
                    for (int i = 0; i < sides; i++) {
                        float a0 = phase + i * Mathf.PI * 2f / sides;
                        float a1 = phase + (i + 1) * Mathf.PI * 2f / sides;
                        int e0 = Add(center + new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)) * radius, new Vector2(radius * uvScale, 0));
                        int e1 = Add(center + new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1)) * radius, new Vector2(radius * uvScale, radius * uvScale));
                        Tri(c, e0, e1, top ? Vector3.up : Vector3.down);
                    }
                }
            }
        }

        // An eight-sided timber through `path`, `sizes` across its flats, which face `across` (x unless given) and
        // along each point's `facing`, with both ends closed. Its faces share their edges, so it shades round; u runs
        // along it, so the grain follows it.
        public void Timber(IList<Vector3> path, IList<Vector3> facing, IList<float> sizes, float uvScale = 0.5f, Vector3? across = null) {
            Vector3 x = across ?? Vector3.right;
            const int sides = 8;
            int[] previous = null;
            float along = 0f;
            for (int i = 0; i < path.Count; i++) {
                if (i > 0) {
                    along += Vector3.Distance(path[i - 1], path[i]);
                }
                Vector3 n = facing[i].normalized;
                float radius = sizes[i] * 0.5f / Mathf.Cos(Mathf.PI / sides);
                float side = 2f * radius * Mathf.Sin(Mathf.PI / sides);
                // The seam where u wraps is the corner beside the inward flat, inside the hull.
                int[] ring = new int[sides + 1];
                for (int s = 0; s <= sides; s++) {
                    float a = (s - 0.5f) * Mathf.PI * 2f / sides - Mathf.PI * 0.5f;
                    ring[s] = Add(path[i] + (x * Mathf.Cos(a) + n * Mathf.Sin(a)) * radius, new Vector2(along * uvScale, s * side * uvScale));
                }
                if (previous != null) {
                    for (int s = 0; s < sides; s++) {
                        Vector3 outward = Vertices[ring[s]] + Vertices[ring[s + 1]] - 2f * path[i];
                        Quad(previous[s], previous[s + 1], ring[s + 1], ring[s], outward);
                    }
                }
                previous = ring;
            }
            foreach (int end in new[] { 0, path.Count - 1 }) {
                Vector3 outward = end == 0 ? path[0] - path[1] : path[end] - path[end - 1];
                int c = Add(path[end], Vector2.zero);
                int first = Vertices.Count;
                float radius = sizes[end] * 0.5f / Mathf.Cos(Mathf.PI / sides);
                Vector3 n = facing[end].normalized;
                for (int s = 0; s < sides; s++) {
                    float a = (s + 0.5f) * Mathf.PI * 2f / sides;
                    Add(path[end] + (x * Mathf.Cos(a) + n * Mathf.Sin(a)) * radius, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius * uvScale);
                }
                for (int s = 0; s < sides; s++) {
                    Tri(c, first + s, first + (s + 1) % sides, outward);
                }
            }
        }

        // A round log from a to b with closed ends, narrowing to `endRadius` at b if one is given; u runs along it.
        public void Rod(Vector3 a, Vector3 b, float radius, int sides = 8, float uvScale = 0.5f, float endRadius = -1f) {
            Vector3 dir = b - a;
            float length = dir.magnitude;
            if (length < 1e-4f) {
                return;
            }
            dir /= length;
            float end = endRadius < 0f ? 1f : endRadius / radius;
            Vector3 u = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.9f ? Vector3.right : Vector3.up).normalized * radius;
            Vector3 v = Vector3.Cross(dir, u).normalized * radius;
            float side = 2f * radius * Mathf.Sin(Mathf.PI / sides) * uvScale;
            for (int i = 0; i < sides; i++) {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = u * Mathf.Cos(a0) + v * Mathf.Sin(a0);
                Vector3 d1 = u * Mathf.Cos(a1) + v * Mathf.Sin(a1);
                int v0 = Add(a + d0, new Vector2(0f, i * side));
                int v1 = Add(a + d1, new Vector2(0f, (i + 1) * side));
                int v2 = Add(b + d1 * end, new Vector2(length * uvScale, (i + 1) * side));
                int v3 = Add(b + d0 * end, new Vector2(length * uvScale, i * side));
                Quad(v0, v1, v2, v3, d0 + d1);
            }
            Disc(a, -dir, u, radius, sides);
            Disc(b, dir, u, radius * end, sides);
        }

        public void Disc(Vector3 center, Vector3 normal, Vector3 along, float radius, int sides = 8) {
            Vector3 u = along.normalized * radius;
            Vector3 v = Vector3.Cross(normal.normalized, along.normalized) * radius;
            int c = Add(center, new Vector2(0.5f, 0.5f));
            for (int i = 0; i < sides; i++) {
                float a0 = i * Mathf.PI * 2f / sides;
                float a1 = (i + 1) * Mathf.PI * 2f / sides;
                int e0 = Add(center + u * Mathf.Cos(a0) + v * Mathf.Sin(a0), new Vector2(0.5f + 0.5f * Mathf.Cos(a0), 0.5f + 0.5f * Mathf.Sin(a0)));
                int e1 = Add(center + u * Mathf.Cos(a1) + v * Mathf.Sin(a1), new Vector2(0.5f + 0.5f * Mathf.Cos(a1), 0.5f + 0.5f * Mathf.Sin(a1)));
                Tri(c, e0, e1, normal);
            }
        }

        // A board cut to the convex outline `side`, seen from the side as (z, y), and lying between x0 and x1. Its
        // grain runs along `grain`.
        public void Panel(IList<Vector2> side, float x0, float x1, Vector2 grain, float uvScale = 0.5f) {
            Vector2 cross = Vector2.Perpendicular(grain);
            Vector2 middle = Vector2.zero;
            foreach (Vector2 p in side) {
                middle += p / side.Count;
            }
            foreach (float x in new[] { x0, x1 }) {
                int first = Vertices.Count;
                foreach (Vector2 p in side) {
                    Add(new Vector3(x, p.y, p.x), new Vector2(Vector2.Dot(p, grain), Vector2.Dot(p, cross)) * uvScale);
                }
                for (int i = 1; i + 1 < side.Count; i++) {
                    Tri(first, first + i, first + i + 1, x == x0 ? Vector3.left : Vector3.right);
                }
            }
            for (int i = 0; i < side.Count; i++) {
                Vector2 a = side[i], b = side[(i + 1) % side.Count];
                float u0 = Vector2.Dot(a, grain) * uvScale, u1 = Vector2.Dot(b, grain) * uvScale, v = (x1 - x0) * uvScale;
                Vector2 outward = (a + b) * 0.5f - middle;
                Quad(Add(new Vector3(x0, a.y, a.x), new Vector2(u0, 0f)), Add(new Vector3(x1, a.y, a.x), new Vector2(u0, v)),
                    Add(new Vector3(x1, b.y, b.x), new Vector2(u1, v)), Add(new Vector3(x0, b.y, b.x), new Vector2(u1, 0f)), new Vector3(0f, outward.y, outward.x));
            }
        }

        // The part of a convex outline on the side of the line through `at` that `keep` points to.
        public static List<Vector2> Clip(List<Vector2> outline, Vector2 at, Vector2 keep) {
            List<Vector2> cut = new List<Vector2>();
            for (int i = 0; i < outline.Count; i++) {
                Vector2 a = outline[i], b = outline[(i + 1) % outline.Count];
                float da = Vector2.Dot(a - at, keep), db = Vector2.Dot(b - at, keep);
                if (da >= 0f) {
                    cut.Add(a);
                }
                if (da * db < 0f) {
                    cut.Add(Vector2.Lerp(a, b, da / (da - db)));
                }
            }
            return cut;
        }

        public void Append(MeshData other, Vector3 offset) {
            int start = Vertices.Count;
            if (offset == Vector3.zero) {
                Vertices.AddRange(other.Vertices);
            } else {
                foreach (Vector3 v in other.Vertices) {
                    Vertices.Add(v + offset);
                }
            }
            Uvs.AddRange(other.Uvs);
            if (other.Normals.Count == other.Vertices.Count && Normals.Count == start) {
                Normals.AddRange(other.Normals);
            }
            foreach (int t in other.Triangles) {
                Triangles.Add(start + t);
            }
        }

        public Mesh ToMesh(string name, Vector3 offset = default) {
            Mesh mesh = new Mesh { name = name };
            if (Vertices.Count > 65000) {
                mesh.indexFormat = IndexFormat.UInt32;
            }
            if (offset == Vector3.zero) {
                mesh.SetVertices(Vertices);
            } else {
                mesh.SetVertices(Vertices.Select(v => v + offset).ToList());
            }
            mesh.SetUVs(0, Uvs);
            mesh.SetTriangles(Triangles, 0);
            if (Normals.Count == Vertices.Count) {
                mesh.SetNormals(Normals);
            } else {
                mesh.RecalculateNormals();
            }
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    // What one ship piece looks like: meshes by material, and its colliders, all in the model frame.
    internal sealed class PartGeometry {
        public readonly Dictionary<MatKind, MeshData> Meshes = new Dictionary<MatKind, MeshData>();
        public readonly List<BoxShape> Boxes = new List<BoxShape>();
        // Ropes from a sail's yard down to the side, which a launched ship stretches as the yard turns.
        public readonly List<(Vector3 yard, Vector3 side, float radius)> Braces = new List<(Vector3, Vector3, float)>();
        // What gives a sail's cloth its shape.
        public SailCloth Cloth;
        public readonly List<LightPoint> Lights = new List<LightPoint>();
        public readonly List<ShieldSpot> Shields = new List<ShieldSpot>();
        public ClimbSpot? Climb;
        public readonly List<OarSpot> Oars = new List<OarSpot>();
        public RampSpot? Ramp;
        // Where ropes are tied to a hitching post.
        public Vector3? Hitch;
        // A docking ramp's leaves, raised: what swings down on a launched ship, kept apart from what stays.
        public readonly List<PartGeometry> Leaves = new List<PartGeometry>();
        public TurretSpot? Turret;
        public CatapultSpot? Catapult;
        // The look chosen for the piece's shields or sail.
        public int Look;
        public Color Wood;
        public Color Sail;
        public Color Pattern;
        public Color Metal;
        // The tier whose textures the piece takes; -1 takes the Meadows wood.
        public int Level = -1;

        private static readonly Color RopeColor = new Color(0.55f, 0.44f, 0.29f);
        internal static readonly Color FlameColor = new Color(1f, 0.72f, 0.42f);
        internal static readonly Color WispColor = new Color(0.62f, 0.86f, 1f);

        public Color Tint(MatKind kind) {
            switch (kind) {
                case MatKind.Sail: return Sail;
                case MatKind.SailPattern: return Pattern;
                case MatKind.Metal: return Metal;
                case MatKind.Rope: return RopeColor;
                case MatKind.Flame: return FlameColor;
                case MatKind.Wisp: return WispColor;
                case MatKind.Stone:
                case MatKind.Ceramic: return Color.white;
                default: return Wood;
            }
        }

        // Puts a ramp's raised leaves in with the rest, to be shown as one.
        public void Close() {
            foreach (PartGeometry leaf in Leaves) {
                foreach (KeyValuePair<MatKind, MeshData> pair in leaf.Meshes) {
                    Mesh(pair.Key).Append(pair.Value, Vector3.zero);
                }
            }
            Leaves.Clear();
        }

        public MeshData Mesh(MatKind kind) {
            if (Meshes.TryGetValue(kind, out MeshData data) == false) {
                data = new MeshData();
                Meshes[kind] = data;
            }
            return data;
        }

        public void Box(Vector3 center, Vector3 size, Quaternion rotation, bool buildOnly = false) {
            Boxes.Add(new BoxShape { Center = center, Size = size, Rotation = rotation, BuildOnly = buildOnly });
        }

        // A box between x0 and x1 across the ship whose top runs from (z0, y0) to (z1, y1): a floor, a ledge or a
        // ramp, `thickness` deep under its top.
        public void Slab(float z0, float y0, float z1, float y1, float x0, float x1, float thickness, bool buildOnly = false) {
            if (z1 < z0) {
                (z0, y0, z1, y1) = (z1, y1, z0, y0);
            }
            float dz = z1 - z0;
            float dy = y1 - y0;
            float length = Mathf.Sqrt(dz * dz + dy * dy);
            if (length < 0.01f || x1 - x0 < 0.02f || thickness < 0.01f) {
                return;
            }
            Quaternion tilt = Quaternion.Euler(-Mathf.Atan2(dy, dz) * Mathf.Rad2Deg, 0f, 0f);
            Vector3 top = new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f);
            Box(top - tilt * Vector3.up * (thickness * 0.5f), new Vector3(x1 - x0, thickness, length), tilt, buildOnly);
        }

        // A box along the segment a-b of a cross-section (x, y), running from zMin to zMax.
        public void SectionBox(Vector2 a, Vector2 b, float zMin, float zMax, float thickness, bool buildOnly = false) {
            Vector2 d = b - a;
            if (d.magnitude < 0.02f) {
                return;
            }
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            Vector2 mid = (a + b) * 0.5f;
            Box(new Vector3(mid.x, mid.y, (zMin + zMax) * 0.5f), new Vector3(d.magnitude, thickness, zMax - zMin), Quaternion.Euler(0, 0, angle), buildOnly);
        }
    }
}
