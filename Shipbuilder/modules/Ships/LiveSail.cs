using Shipbuilder.modules.Geometry;
using System.Collections.Generic;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // A launched ship's sail: it turns about its mast, rolls up to its yard and takes the shape the wind gives it.
    // Every machine works this out for itself from the wind, which the game keeps the same for all.
    internal sealed class LiveSail {
        private sealed class Cloth {
            public int Kind;
            public Mesh Mesh;
            public Renderer Shown;
            public Vector3[] Vertices, Normals;
            public Vector4[] Tangents;
        }

        // The game's share of the push for a wind from dead astern, where a square sail is already full.
        private const float WindAstern = 0.7f;
        // The cloth moves slowly enough to be drawn this many seconds apart; only a sail being set or furled needs every frame.
        private const float Interval = 1f / 30f;

        internal readonly Transform Pivot;
        // How far it turns either way before it would foul the masts beside it.
        private readonly float limit;
        private readonly SailCloth shape;
        private readonly List<Cloth> cloths = new List<Cloth>();
        private readonly Vector3[] points, normals, across;
        private readonly float seed = Random.Range(0f, 100f);
        private float filling;
        // Its shape has changed since its meshes were last given it.
        private bool stale;
        private float sinceShown = Random.Range(0f, Interval);
        private Air air;

        internal Air Air => air;

        internal LiveSail(Transform pivot, float limit, SailCloth shape) {
            Pivot = pivot;
            this.limit = limit;
            this.shape = shape;
            air.Phase = seed;
            points = new Vector3[shape.Nodes];
            normals = new Vector3[shape.Nodes];
            across = new Vector3[shape.Nodes];
        }

        internal void Add(int kind, Mesh mesh, Renderer shown) {
            mesh.MarkDynamic();
            // Room for every shape it takes, so its bounds need no working out again.
            Bounds bounds = mesh.bounds;
            bounds.Expand(new Vector3(1f, 2f, bounds.size.x * 0.5f));
            cloths.Add(new Cloth { Kind = kind, Mesh = mesh, Shown = shown, Vertices = mesh.vertices, Normals = mesh.normals, Tangents = mesh.tangents });
            mesh.bounds = bounds;
        }

        // `drop` is how much of the sail is set and `drive` the share of the wind's push the ship gets at this heading,
        // none with its head to the wind.
        internal void Update(float turn, float drop, float drive, Vector3 wind, float strength, float dt) {
            Pivot.localRotation = Quaternion.Euler(0f, Mathf.Clamp(turn, -limit, limit), 0f);
            stale |= drop > 0f || air.Drop > 0f;
            bool moving = drop != air.Drop;
            air.Drop = drop;
            float gust = 1f + (0.3f + 0.2f * strength) * (Mathf.PerlinNoise(seed, Time.time * 0.5f) - 0.5f);
            float full = Mathf.Min(1f, drive / WindAstern) * Mathf.Lerp(0.4f, 1f, Mathf.Sqrt(strength)) * gust;
            // A loose spring, so a sail that catches the wind fills past its shape and settles.
            dt = Mathf.Min(dt, 0.05f);
            filling += ((full - air.Fill) * 10f - filling * 3.5f) * dt;
            air.Fill = Mathf.Clamp(air.Fill + filling * dt, 0f, SailCloth.Fullest);
            air.Slack = Mathf.MoveTowards(air.Slack, drive > 0.01f ? 0f : Mathf.Lerp(0.3f, 1f, strength), dt * 0.8f);
            air.Lean = Mathf.MoveTowards(air.Lean, Vector3.Dot(wind, Pivot.right), dt * 0.8f);
            air.Phase += Mathf.Lerp(4f, 15f, strength) * dt;
            sinceShown += dt;
            if (stale && (moving || sinceShown >= Interval) && cloths.Exists(c => c.Shown.isVisible)) {
                Show();
            }
        }

        internal void Show() {
            stale = false;
            sinceShown = 0f;
            shape.Shape(air, points, normals, across);
            foreach (Cloth cloth in cloths) {
                shape.Dress(cloth.Kind, points, normals, cloth.Vertices, cloth.Normals);
                for (int k = 0; k < cloth.Tangents.Length; k++) {
                    Vector3 along = across[shape.Node(cloth.Kind, k)];
                    cloth.Tangents[k] = new Vector4(along.x, along.y, along.z, cloth.Tangents[k].w);
                }
                cloth.Mesh.vertices = cloth.Vertices;
                cloth.Mesh.normals = cloth.Normals;
                cloth.Mesh.tangents = cloth.Tangents;
            }
        }
    }
}
