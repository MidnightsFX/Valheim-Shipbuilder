using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // What the wind is doing to a sail, and how much of it is set.
    internal struct Air {
        // From 0, rolled up on its yard, to 1, all of it hanging.
        public float Drop;
        // How full of wind it is, to about 1.
        public float Fill;
        // From 0, drawing, to 1, shaking loose with the ship's head to the wind.
        public float Slack;
        // The wind's push along the yard, -1 to 1, which carries the belly to that side.
        public float Lean;
        // How far the swells and ripples have run, in radians.
        public float Phase;
    }

    // The cloth of one sail, in the frame of its mast: a grid hanging from the yard by its whole head and held at its
    // two lower corners, so it bellies forward between them. The game's own sails are MagicaCloth, but that knows
    // nothing of the next mast; this shape keeps within Reach, which is what Masts.Turn leaves room for.
    internal sealed class SailCloth {
        // The deepest a full sail bellies, its ripples reach and an empty one flaps, as shares of its width.
        private const float Belly = 0.22f;
        private const float Ripple = 0.018f;
        private const float Flap = 0.14f;
        // The share of the belly that comes and goes as swells of wind roll down the cloth.
        private const float Swell = 0.5f;
        // The fullest a gust fills a sail.
        internal const float Fullest = 1.1f;
        private const int Columns = 12, Rows = 14;
        // As thick as rolled cloth packs, for the size of a furled sail's roll, and the ties that pinch it.
        private const float Packing = 0.03f;
        private const int Ties = 4;
        private const float HalfThickness = 0.004f;
        // A sail on the slipway, where no wind is asked for.
        internal static readonly Air Resting = new Air { Drop = 1f, Fill = 0.5f };
        internal static readonly MatKind[] Kinds = { MatKind.Sail, MatKind.SailPattern };

        private readonly float width, height, head, front;
        private readonly int look;
        private readonly bool mirrored;
        private readonly float[] us, ws;
        private readonly Row[] hanging;
        // For each kind of cloth, the grid point and the face (1 forward, -1 aft) of each of its vertices.
        private readonly (int node, float side)[][] corners = new (int, float)[Kinds.Length][];

        internal int Nodes => us.Length * ws.Length;

        // `head` is the height of the yard's underside and `front` how far ahead of the mast the cloth hangs. A
        // `mirrored` sail wears the other way round, so two sails side by side are not worn alike.
        internal SailCloth(int look, float width, float height, float head, float front, bool mirrored) {
            this.look = look;
            this.mirrored = mirrored;
            this.width = width;
            this.height = height;
            this.head = head;
            this.front = front;
            (List<float> across, List<float> down) = SailLooks.Lines(look, width, height);
            us = Divide(across, Columns);
            ws = Divide(down, Rows);
            hanging = new Row[ws.Length];
        }

        // The furthest the cloth can reach ahead of where it hangs; it flaps only as far as it is empty.
        internal static float Reach(float width) => (Belly + Ripple) * Fullest * width;

        private struct Set {
            public float Hung, Rolled, Roll, Depth, Ripple, Shift, Lift, Draw;
        }

        private struct Column {
            public float U, Round, Pinch, Corner;
            public Waves Waves, Swells;
        }

        private struct Row {
            public bool IsRolled;
            public float Sin, Cos, Down, F, Deep, Middle;
            public Waves Waves, Swells;
        }

        // Three waves running down and across the sail, each a sine of a sum of an angle of its row and one of its
        // column, kept apart so that no point needs a sine of its own.
        private struct Waves {
            private readonly float s1, c1, s2, c2, s3, c3;

            internal Waves(float a, float b, float c) {
                (s1, c1, s2, c2, s3, c3) = (Mathf.Sin(a), Mathf.Cos(a), Mathf.Sin(b), Mathf.Cos(b), Mathf.Sin(c), Mathf.Cos(c));
            }

            internal static float Sum(in Waves p, in Waves q) =>
                0.5f * (p.s1 * q.c1 + p.c1 * q.s1) + 0.3f * (p.s2 * q.c2 + p.c2 * q.s2) + 0.2f * (p.s3 * q.c3 + p.c3 * q.s3);
        }

        private Set For(in Air air) {
            float hung = height * Mathf.Clamp01(air.Drop);
            float depth = Belly * width * air.Fill * air.Drop * (2f - air.Drop);
            return new Set {
                Hung = hung,
                Rolled = height - hung,
                Roll = Mathf.Sqrt((height - hung) * Packing / Mathf.PI),
                Depth = depth,
                Ripple = width * air.Drop * Mathf.Lerp(Ripple * Mathf.Max(0.3f, air.Fill), Flap, air.Slack * (1f - air.Fill)),
                Shift = Mathf.Pow(2f, 0.6f * air.Lean),
                // What the belly takes up, the foot rises and the sides draw in by.
                Lift = 0.9f * depth * depth / Mathf.Max(hung, 0.5f * width),
                Draw = 0.35f * depth / width,
            };
        }

        private static Column Across(float u, in Set set, float phase) {
            return new Column {
                U = u,
                Round = Mathf.Sin(Mathf.PI * Mathf.Pow(u, set.Shift)),
                Pinch = Mathf.Min(1f, 0.5f + 5f * Mathf.Min(u, 1f - u)) * (0.7f + 0.3f * Mathf.Abs(Mathf.Sin(Mathf.PI * Ties * u))),
                Corner = Mathf.Pow(2f * u - 1f, 4f),
                Waves = new Waves(3.8f * u - phase, 10.7f * u - 1.5f * phase, -8.2f * u - 0.6f * phase),
                Swells = new Waves(1.9f * u - 0.45f * phase, -3.4f * u - 0.31f * phase, 5.1f * u - 0.7f * phase),
            };
        }

        // The cloth rolls onto the yard from its head, so the pattern goes up into the roll as the sail is furled.
        private Row Along(float w, in Set set) {
            float down = w * height - set.Rolled;
            if (down < 0f) {
                float angle = 2f * Mathf.PI * -down / set.Rolled;
                return new Row { IsRolled = true, Sin = Mathf.Sin(angle), Cos = Mathf.Cos(angle) };
            }
            float f = set.Hung > 0.001f ? down / set.Hung : 0f;
            return new Row { Down = down, F = f, Deep = Mathf.Sin(0.8f * Mathf.PI * f), Middle = Mathf.Sin(Mathf.PI * f), Waves = new Waves(5.7f * f, -3.1f * f, 6.9f * f), Swells = new Waves(3.6f * f, 2.2f * f, 4.7f * f) };
        }

        private Vector3 Point(in Column c, in Row r, in Set set, in Air air) {
            float x = (c.U - 0.5f) * width;
            float roll = set.Roll * c.Pinch;
            float y = head - 0.6f * roll;
            float z = front + 0.6f * roll;
            if (r.IsRolled) {
                return new Vector3(x, y - roll * r.Cos, z + roll * r.Sin);
            }
            float edge = 1f - c.Round;
            // Swells only take from the belly, so the fullest one still keeps within Reach.
            float full = 1f - Swell * (0.5f - 0.5f * Waves.Sum(r.Swells, c.Swells));
            float belly = set.Depth * full * (r.Deep * c.Round + 0.6f * r.Middle * edge);
            // Always forward, as the mast is close behind; most at the free edges of a full sail, all over a slack one.
            float ripple = set.Ripple * (0.5f + 0.5f * Waves.Sum(r.Waves, c.Waves)) * r.F * Mathf.Lerp(0.4f + 0.6f * edge, 1f, air.Slack) * (1f - c.Corner * r.F);
            return new Vector3(x * (1f - set.Draw * r.Middle), y - roll - r.Down + set.Lift * full * full * r.F * r.F * c.Round, z + belly + ripple);
        }

        private Vector3 At(float u, float w, in Air air) {
            Set set = For(air);
            return Point(Across(u, set, air.Phase), Along(w, set), set, air);
        }

        // Where every grid point is, with its forward normal and its direction across the sail.
        internal void Shape(in Air air, Vector3[] points, Vector3[] normals, Vector3[] across) {
            Set set = For(air);
            int columns = us.Length, rows = ws.Length;
            for (int j = 0; j < rows; j++) {
                hanging[j] = Along(ws[j], set);
            }
            for (int i = 0; i < columns; i++) {
                Column c = Across(us[i], set, air.Phase);
                for (int j = 0; j < rows; j++) {
                    points[i * rows + j] = Point(c, hanging[j], set, air);
                }
            }
            for (int i = 0; i < columns; i++) {
                for (int j = 0; j < rows; j++) {
                    int at = i * rows + j;
                    Vector3 right = points[Mathf.Min(i + 1, columns - 1) * rows + j] - points[Mathf.Max(i - 1, 0) * rows + j];
                    Vector3 down = points[i * rows + Mathf.Min(j + 1, rows - 1)] - points[i * rows + Mathf.Max(j - 1, 0)];
                    normals[at] = Vector3.Cross(down, right).normalized;
                    across[at] = right.normalized;
                }
            }
        }

        // The vertices of one kind of cloth on a grid given by Shape.
        internal void Dress(int kind, Vector3[] points, Vector3[] normals, Vector3[] vertices, Vector3[] facing) {
            (int node, float side)[] of = corners[kind];
            for (int k = 0; k < of.Length; k++) {
                (int node, float side) = of[k];
                Vector3 normal = normals[node] * side;
                vertices[k] = points[node] + normal * HalfThickness;
                facing[k] = normal;
            }
        }

        internal int Node(int kind, int vertex) => corners[kind][vertex].node;

        // Both faces of the sail at rest, `at` the foot of its mast. Each cell between the pattern's edges goes to the
        // field's or the pattern's colour; the texture covers the whole sail once, so no patch or stain on it repeats.
        internal void Write(PartGeometry g, Vector3 at) {
            Vector3[] points = new Vector3[Nodes], normals = new Vector3[Nodes];
            Shape(Resting, points, normals, new Vector3[Nodes]);
            int rows = ws.Length;
            for (int kind = 0; kind < Kinds.Length; kind++) {
                MeshData mesh = g.Mesh(Kinds[kind]);
                List<(int, float)> of = new List<(int, float)>();
                foreach (float side in new[] { 1f, -1f }) {
                    Dictionary<int, int> made = new Dictionary<int, int>();
                    int Vertex(int i, int j) {
                        int node = i * rows + j;
                        if (made.TryGetValue(node, out int index) == false) {
                            index = mesh.Add(at + points[node] + normals[node] * side * HalfThickness, new Vector2(mirrored ? 1f - us[i] : us[i], 1f - ws[j]));
                            mesh.Normals.Add(normals[node] * side);
                            of.Add((node, side));
                            made[node] = index;
                        }
                        return index;
                    }
                    for (int i = 0; i + 1 < us.Length; i++) {
                        for (int j = 0; j + 1 < rows; j++) {
                            if (SailLooks.InPattern(look, (us[i] + us[i + 1]) * 0.5f, (ws[j] + ws[j + 1]) * 0.5f, width, height) == (kind == 1)) {
                                mesh.Quad(Vertex(i, j), Vertex(i + 1, j), Vertex(i + 1, j + 1), Vertex(i, j + 1), Vector3.forward * side);
                            }
                        }
                    }
                }
                corners[kind] = of.ToArray();
            }
            AddBoxes(g, at);
        }

        // Thin boxes along the cloth for the slipway, where the sail is aimed at to restyle it or take it down.
        // They follow the belly, so an aim past the cloth at the deck is not stopped where no cloth is, and stop
        // short of the foot, which can hang at head height over the deck.
        private void AddBoxes(PartGeometry g, Vector3 at) {
            const int columns = 4, rows = 3;
            float reach = Mathf.Max(0.3f, height - 0.3f) / height;
            Vector3 Corner(int i, int j) => at + At(i / (float)columns, reach * j / rows, Resting);
            for (int i = 0; i < columns; i++) {
                for (int j = 0; j < rows; j++) {
                    Vector3 a = Corner(i, j), b = Corner(i + 1, j), c = Corner(i, j + 1), d = Corner(i + 1, j + 1);
                    Vector3 right = (b - a + d - c) * 0.5f;
                    Vector3 down = (c - a + d - b) * 0.5f;
                    g.Box((a + b + c + d) * 0.25f, new Vector3(right.magnitude, down.magnitude, 0.15f), Quaternion.LookRotation(Vector3.Cross(down, right), -down), buildOnly: true);
                }
            }
        }

        // The edges in `lines` with 0 and 1, and more between them so no cell is wider than 1 / `steps`.
        private static float[] Divide(List<float> lines, int steps) {
            List<float> edges = lines.Concat(new[] { 0f, 1f }).Where(t => t >= 0f && t <= 1f).OrderBy(t => t).ToList();
            List<float> all = new List<float> { 0f };
            for (int k = 1; k < edges.Count; k++) {
                float a = edges[k - 1], b = edges[k];
                if (b - a < 1e-4f) {
                    continue;
                }
                int n = Mathf.Max(1, Mathf.CeilToInt((b - a) * steps - 0.01f));
                for (int s = 1; s <= n; s++) {
                    all.Add(Mathf.Lerp(a, b, s / (float)n));
                }
            }
            return all.ToArray();
        }
    }
}
