using Shipbuilder.modules.Parts;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // A post on deck to tie tame animals and carts to: a square timber with a bar through its head, and a ring or a
    // turn of rope under it.
    internal static class Hitches {
        internal const float Radius = 0.22f;
        private const float Height = 1.15f;
        private const float Bar = 0.38f;

        // One to about every eight metres of ship.
        internal static int Limit(ShipModel m) => Mathf.Clamp(1 + Mathf.FloorToInt((m.BowTip - m.SternTip) / 8f), 1, 4);

        internal static void Build(PartGeometry g, ShipModel m, PartRecord p) {
            Vector3 foot = new Vector3(p.X, m.HasKeel ? m.FloorAt(p.Z) : 0f, p.Z);
            MeshData dark = g.Mesh(MatKind.Dark);
            float size = 0.15f + 0.006f * p.Shape.Level;
            dark.Beam(foot - Vector3.up * 0.03f, foot + Vector3.up * Height, Vector3.forward, size, size);
            dark.Beam(foot, foot + Vector3.up * 0.09f, Vector3.forward, size + 0.12f, size + 0.12f);
            Vector3 head = foot + Vector3.up * (Height - 0.14f);
            dark.Beam(head - Vector3.forward * Bar, head + Vector3.forward * Bar, Vector3.up, 0.08f, 0.08f);
            foreach (float s in new[] { -1f, 1f }) {
                dark.Beam(foot + new Vector3(0f, Height - 0.42f, s * size * 0.5f), head + Vector3.forward * (s * 0.26f), Vector3.right, 0.05f, 0.05f);
            }
            MeshData rope = g.Mesh(MatKind.Rope);
            for (int i = 0; i < 4; i++) {
                rope.Cylinder(foot + Vector3.up * (0.52f + 0.035f * i), 0.034f, size * 0.74f, 10, 1f, capped: true);
            }
            if (Fittings.Roped(p.Shape) == false) {
                MeshData metal = g.Mesh(MatKind.Metal);
                metal.Beam(foot + Vector3.up * (Height - 0.03f), foot + Vector3.up * (Height + 0.02f), Vector3.forward, size + 0.03f, size + 0.03f);
                foreach (float s in new[] { -1f, 1f }) {
                    metal.Beam(head + Vector3.forward * (s * (Bar - 0.03f)), head + Vector3.forward * (s * (Bar + 0.01f)), Vector3.up, 0.1f, 0.1f);
                }
            }
            g.Hitch = head;
            g.Box(foot + Vector3.up * Height * 0.5f, new Vector3(size + 0.1f, Height, size + 0.1f), Quaternion.identity);
        }
    }
}
