using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // The carvings on the bow and stern posts, one of each per tier, made in AssetForge and shipped in the mod's
    // asset bundle, a folder each under ShipbuilderUnity/Assets/Shipbuilder/Bundle/Carvings. Their meshes are
    // copied into the bow's and stern's own meshes, scaled to the ship, so a launched ship still draws each
    // material once.
    internal static class Carvings {
        private sealed class Carving {
            public Vector3[] Vertices;
            public Vector3[] Normals;
            public Vector2[] Uvs;
            public int[] Triangles;
            // The open edge left by the cut, as pairs of vertices in the order the faces above them run.
            public int[] Rim;
            // From the cut to its top, and the neck's size at the cut: across and fore and aft.
            public float Height;
            public float Width;
            public float Depth;
            public Material Material;
        }

        // The Meadows ship is plain: its bow and stern carry no carving.
        private static readonly string[] Tiers = { null, "black forest", "swamp", "mountain", "plains", "mistlands", "ashlands", "deep north" };
        // Per carving, as tools/Carvings/measure.py finds it and checked by eye: the degrees it turns about the
        // vertical so that its head, or the outer arc of its curl, faces +z, outboard; and the share of its height
        // taken by the plinth it was modelled on, which is cut away so the neck can grow out of the stem. An
        // AssetForge model stands as its concept was drawn, and a gradual taper or a plinthless neck fools any
        // rule for finding a plinth at load.
        private static readonly (float Turn, float Plinth)[] Prow = {
            default, (0f, 0.13f), (0f, 0.08f), (0f, 0.04f), (0f, 0f), (0f, 0.14f), (0f, 0.07f), (0f, 0.05f),
        };
        private static readonly (float Turn, float Plinth)[] Stern = {
            default, (90f, 0.11f), (-90f, 0.07f), (90f, 0.09f), (0f, 0.10f), (90f, 0.09f), (-90f, 0.10f), (180f, 0.09f),
        };
        private static readonly Dictionary<(int, bool), Carving> carvings = new Dictionary<(int, bool), Carving>();

        internal static int Loaded => carvings.Count;

        internal static void Init(Material wood) {
            AssetBundle bundle = Shipbuilder.EmbeddedResourceBundle;
            if (bundle == null) {
                Logger.LogWarning("The mod's asset bundle is missing; ships will have no carvings.");
                return;
            }
            string[] names = bundle.GetAllAssetNames();
            for (int level = 0; level < Tiers.Length; level++) {
                if (Tiers[level] == null) {
                    continue;
                }
                foreach (bool bow in new[] { true, false }) {
                    string folder = $"/carvings/{Tiers[level]} {(bow ? "prow" : "stern")} carving/";
                    string[] files = names.Where(n => n.Contains(folder)).ToArray();
                    string model = files.FirstOrDefault(n => n.EndsWith(".fbx"));
                    GameObject root = model != null ? bundle.LoadAsset<GameObject>(model) : null;
                    Carving carving = root != null ? Read(root, bow ? Prow[level] : Stern[level]) : null;
                    if (carving == null) {
                        Logger.LogWarning($"No {Tiers[level]} {(bow ? "prow" : "stern")} carving in the asset bundle.");
                        continue;
                    }
                    carving.Material = MaterialOf(wood, $"sb_carving_{level}_{(bow ? "prow" : "stern")}",
                        Texture(bundle, files, "_basecolor"), Texture(bundle, files, "_normal"), Texture(bundle, files, "_emission"));
                    carvings[(level, bow)] = carving;
                }
            }
        }

        private static Texture2D Texture(AssetBundle bundle, string[] files, string suffix) {
            string file = files.FirstOrDefault(n => n.EndsWith(suffix + ".png"));
            return file != null ? bundle.LoadAsset<Texture2D>(file) : null;
        }

        private static Material MaterialOf(Material wood, string name, Texture2D main, Texture2D normals, Texture2D glow) {
            Material material = new Material(wood) { name = name, color = Color.white };
            material.SetTexture("_MainTex", main);
            material.SetTextureScale("_MainTex", Vector2.one);
            material.SetTextureOffset("_MainTex", Vector2.zero);
            if (normals != null && material.HasProperty("_BumpMap")) {
                material.SetTexture("_BumpMap", normals);
                material.SetTextureScale("_BumpMap", Vector2.one);
                material.SetTextureOffset("_BumpMap", Vector2.zero);
                material.EnableKeyword("_NORMALMAP");
            }
            // AssetForge paints no glow, so the Mistlands eitr inlay comes from a mask drawn from the paint
            // (tools/Carvings/glow_mask.py).
            if (glow != null && material.HasProperty("_EmissionMap")) {
                material.SetTexture("_EmissionMap", glow);
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", Color.white * 2f);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return material;
        }

        // The model's full-detail mesh in its own frame, turned to face +z, with the post's foot at the origin.
        private static Carving Read(GameObject root, (float Turn, float Plinth) fit) {
            MeshFilter filter = root.GetComponentsInChildren<MeshFilter>(true)
                .Where(f => f.sharedMesh != null && f.sharedMesh.isReadable && f.name.ToLowerInvariant().Contains("collider") == false)
                .OrderByDescending(f => f.name.ToLowerInvariant().Contains("lod0"))
                .ThenByDescending(f => f.sharedMesh.vertexCount)
                .FirstOrDefault();
            if (filter == null) {
                return null;
            }
            Mesh mesh = filter.sharedMesh;
            Matrix4x4 toModel = Matrix4x4.Rotate(Quaternion.Euler(0f, fit.Turn, 0f)) * root.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            List<Vector3> vertices = mesh.vertices.Select(v => toModel.MultiplyPoint3x4(v)).ToList();
            List<Vector3> normals = mesh.normals.Length == vertices.Count ? mesh.normals.Select(n => toModel.MultiplyVector(n).normalized).ToList() : null;
            List<Vector2> uvs = mesh.uv.Length == vertices.Count ? mesh.uv.ToList() : Enumerable.Repeat(Vector2.zero, vertices.Count).ToList();
            int[] triangles = mesh.triangles;

            float low = vertices.Min(v => v.y);
            float height = vertices.Max(v => v.y) - low;
            // A little above the lowest point even without a plinth, so the cut opens the foot's flat underside
            // and leaves a rim for the skirt.
            float cut = low + Mathf.Max(fit.Plinth, 0.005f) * height;

            // Faces crossing the cut are clipped to it, so the rim lies flat on the cut. Each edge it crosses
            // gets one new vertex, shared by the faces on either side.
            Dictionary<(int, int), int> crossings = new Dictionary<(int, int), int>();
            int Cross(int a, int b) {
                (int, int) key = a < b ? (a, b) : (b, a);
                if (crossings.TryGetValue(key, out int made) == false) {
                    float f = (cut - vertices[a].y) / (vertices[b].y - vertices[a].y);
                    made = vertices.Count;
                    vertices.Add(Vector3.Lerp(vertices[a], vertices[b], f));
                    normals?.Add(Vector3.Lerp(normals[a], normals[b], f).normalized);
                    uvs.Add(Vector2.Lerp(uvs[a], uvs[b], f));
                    crossings[key] = made;
                }
                return made;
            }
            List<int> clipped = new List<int>();
            List<int> rim = new List<int>();
            for (int i = 0; i < triangles.Length; i += 3) {
                int[] t = { triangles[i], triangles[i + 1], triangles[i + 2] };
                int above = t.Count(v => vertices[v].y >= cut);
                if (above == 3) {
                    clipped.AddRange(t);
                    continue;
                }
                if (above == 0) {
                    continue;
                }
                // Turned so that a lone vertex above comes first, or a lone vertex below last, keeping the
                // faces' winding.
                int s = Enumerable.Range(0, 3).First(j => above == 1 ? vertices[t[j]].y >= cut : vertices[t[(j + 2) % 3]].y < cut);
                int a = t[s], b = t[(s + 1) % 3], c = t[(s + 2) % 3];
                if (above == 1) {
                    int p = Cross(a, b), q = Cross(a, c);
                    clipped.AddRange(new[] { a, p, q });
                    rim.Add(p);
                    rim.Add(q);
                } else {
                    int p = Cross(b, c), q = Cross(c, a);
                    clipped.AddRange(new[] { a, b, p, a, p, q });
                    rim.Add(p);
                    rim.Add(q);
                }
            }
            if (rim.Count == 0) {
                return null;
            }
            Vector2 min = new Vector2(rim.Min(v => vertices[v].x), rim.Min(v => vertices[v].z));
            Vector2 max = new Vector2(rim.Max(v => vertices[v].x), rim.Max(v => vertices[v].z));
            Vector3 anchor = new Vector3((min.x + max.x) * 0.5f, cut, (min.y + max.y) * 0.5f);

            Dictionary<int, int> kept = new Dictionary<int, int>();
            int Keep(int index) {
                if (kept.TryGetValue(index, out int renumbered) == false) {
                    renumbered = kept.Count;
                    kept[index] = renumbered;
                }
                return renumbered;
            }
            int[] keptTriangles = clipped.Select(Keep).ToArray();
            int[] keptRim = rim.Select(Keep).ToArray();
            int[] order = kept.OrderBy(p => p.Value).Select(p => p.Key).ToArray();
            return new Carving {
                Vertices = order.Select(i => vertices[i] - anchor).ToArray(),
                Normals = normals != null ? order.Select(i => normals[i]).ToArray() : null,
                Uvs = order.Select(i => uvs[i]).ToArray(),
                Triangles = keptTriangles,
                Rim = keptRim,
                Height = low + height - cut,
                Width = max.x - min.x,
                Depth = max.y - min.y,
            };
        }

        internal static bool Has(int level, bool bow) => carvings.ContainsKey((level, bow));

        internal static Material MaterialOf(int level, bool bow) => carvings.TryGetValue((level, bow), out Carving carving) ? carving.Material : null;

        // The neck's size, across and fore and aft, where a carving `height` tall meets its post, before any
        // widening.
        internal static Vector2 Neck(int level, bool bow, float height) {
            Carving carving = carvings[(level, bow)];
            float scale = height / Mathf.Max(0.01f, carving.Height);
            return new Vector2(carving.Width, carving.Depth) * scale;
        }

        // The carving `height` tall with its neck on the post at `at`, facing along +z (or -z for `facing` -1),
        // and `widen` times as broad and deep as carved. Below `at` the neck carries on down as a skirt `skirt`
        // long, drawing in or flaring out to the stem it grows out of, `stem` across, so that it rises from the
        // stem as one piece rather than standing on it; the skirt keeps the colours of the neck's foot.
        internal static void Add(MeshData mesh, int level, bool bow, Vector3 at, float height, float facing, float widen, float skirt, float stem) {
            if (carvings.TryGetValue((level, bow), out Carving carving) == false) {
                return;
            }
            float scale = height / Mathf.Max(0.01f, carving.Height);
            Vector3 place = new Vector3(facing * widen, 1f, facing * widen) * scale;
            Vector3 turn = new Vector3(facing / widen, 1f, facing / widen);
            bool keepNormals = carving.Normals != null && mesh.Normals.Count == mesh.Vertices.Count;
            int start = mesh.Vertices.Count;
            for (int i = 0; i < carving.Vertices.Length; i++) {
                mesh.Add(at + Vector3.Scale(carving.Vertices[i], place), carving.Uvs[i]);
                if (keepNormals) {
                    mesh.Normals.Add(Vector3.Scale(carving.Normals[i], turn).normalized);
                }
            }
            foreach (int t in carving.Triangles) {
                mesh.Triangles.Add(start + t);
            }
            if (skirt <= 0f) {
                return;
            }

            const int rings = 4;
            float squeezeX = stem / Mathf.Max(0.01f, carving.Width * scale * widen);
            float squeezeZ = stem / Mathf.Max(0.01f, carving.Depth * scale * widen);
            Dictionary<int, int> below = new Dictionary<int, int>();
            int Ring(int top, int ring) {
                if (ring == 0) {
                    return start + top;
                }
                if (below.TryGetValue(top * rings + ring, out int made) == false) {
                    float t = ring / (float)rings;
                    float ease = t * t * (3f - 2f * t);
                    Vector3 offset = mesh.Vertices[start + top] - at;
                    made = mesh.Add(at + new Vector3(offset.x * Mathf.Lerp(1f, squeezeX, ease), -skirt * t, offset.z * Mathf.Lerp(1f, squeezeZ, ease)), mesh.Uvs[start + top]);
                    if (keepNormals) {
                        // Out from the neck, tipped down where the skirt draws in and up where it flares out.
                        Vector3 across = new Vector3(offset.x, 0f, offset.z);
                        float spread = 6f * t * (1f - t) * (1f - (squeezeX + squeezeZ) * 0.5f) * across.magnitude / skirt;
                        mesh.Normals.Add((across.normalized - Vector3.up * spread).normalized);
                    }
                    below[top * rings + ring] = made;
                }
                return made;
            }
            for (int e = 0; e < carving.Rim.Length; e += 2) {
                int a = carving.Rim[e], b = carving.Rim[e + 1];
                for (int ring = 0; ring < rings; ring++) {
                    int a0 = Ring(a, ring), b0 = Ring(b, ring), a1 = Ring(a, ring + 1), b1 = Ring(b, ring + 1);
                    // The face above runs a to b along the rim, so the skirt runs it b to a, facing the same way.
                    mesh.Triangles.Add(b0); mesh.Triangles.Add(a0); mesh.Triangles.Add(a1);
                    mesh.Triangles.Add(b0); mesh.Triangles.Add(a1); mesh.Triangles.Add(b1);
                }
            }
        }
    }
}
