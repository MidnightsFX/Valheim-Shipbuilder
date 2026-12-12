using Jotunn.Managers;
using Shipbuilder.modules.Geometry;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Shipbuilder.modules.Parts {

    // Where one shield of a row hangs, in the model's frame: the middle of its back, the way its face looks, which
    // way is up on it, and how far across it is.
    internal struct ShieldSpot {
        public Vector3 Back;
        public Vector3 Normal;
        public Vector3 Up;
        public float Diameter;
    }

    // The game's own round shields, hung from a ship's side in any of the colours the game paints them in. A row
    // offers the shield of its own tier and those of every tier before it.
    internal static class ShieldLooks {
        // `body` is how much of the mesh's outline its shield proper fills: the black metal shield's chain studs
        // and the carapace buckler's legs reach past theirs, and are left to stand out past the row's line.
        private static readonly (string item, int tier, float body)[] Catalogue = {
            ("ShieldWood", 0, 1f), ("ShieldBronzeBuckler", 1, 1f), ("ShieldBanded", 2, 1f), ("ShieldSilver", 3, 1f),
            ("ShieldBlackmetal", 4, 0.76f), ("ShieldCarapaceBuckler", 5, 0.82f), ("ShieldFlametal", 6, 1f), ("ShieldGold", 7, 1f),
        };
        private const int ColourBits = 16;
        private static readonly int StyleProperty = Shader.PropertyToID("_Style");

        private sealed class Style {
            public int Id;
            public int Tier;
            public string Name;
            public Mesh Mesh;
            public Mesh Readable;
            public bool ReadFailed;
            public Material[] Materials;
            public int Colours;
            // Turns the mesh so its face looks along +z with its top up, and where the middle of its back is once
            // turned; how big the shield proper is across, and its width as a share of that.
            public Quaternion Facing;
            public Vector3 Back;
            public float Size;
            public float Across;
        }

        private static List<Style> styles;
        private static readonly Dictionary<(int style, int colour), Material[]> painted = new Dictionary<(int, int), Material[]>();

        internal static bool Ready => Styles.Count > 0;

        private static List<Style> Styles {
            get {
                if (styles == null || styles.Count == 0) {
                    styles = Load();
                }
                return styles;
            }
        }

        private static List<Style> Load() {
            List<Style> found = new List<Style>();
            for (int id = 0; id < Catalogue.Length; id++) {
                GameObject prefab = PrefabManager.Instance?.GetPrefab(Catalogue[id].item);
                ItemDrop item = prefab?.GetComponent<ItemDrop>();
                Transform attach = prefab?.transform.Find("attach");
                MeshFilter filter = attach?.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.sharedMesh != null && f.GetComponent<MeshRenderer>() != null);
                if (item == null || filter == null) {
                    continue;
                }
                // A shield is held with its back, where the grip is, towards the attach point's up, whichever way its
                // mesh was made.
                Bounds bounds = filter.sharedMesh.bounds;
                Vector3 size = bounds.size;
                int thin = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
                Vector3 axis = Vector3.zero;
                axis[thin] = 1f;
                Vector3 held = Quaternion.Inverse(Quaternion.Inverse(attach.rotation) * filter.transform.rotation) * Vector3.up;
                Vector3 front = held[thin] >= 0f ? -axis : axis;
                Vector3 up = thin == 1 ? Vector3.forward : Vector3.up;
                Quaternion facing = Quaternion.Inverse(Quaternion.LookRotation(front, up));
                Vector3 min = Vector3.positiveInfinity;
                Vector3 max = Vector3.negativeInfinity;
                for (int corner = 0; corner < 8; corner++) {
                    Vector3 p = facing * new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x, (corner & 2) == 0 ? bounds.min.y : bounds.max.y, (corner & 4) == 0 ? bounds.min.z : bounds.max.z);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
                found.Add(new Style {
                    Id = id,
                    Tier = Catalogue[id].tier,
                    Name = item.m_itemData.m_shared.m_name,
                    Mesh = filter.sharedMesh,
                    Materials = filter.GetComponent<MeshRenderer>().sharedMaterials,
                    Colours = Mathf.Max(1, item.m_itemData.m_shared.m_variants),
                    Facing = facing,
                    Back = new Vector3((min.x + max.x) * 0.5f, (min.y + max.y) * 0.5f, min.z),
                    Size = Mathf.Max(max.x - min.x, max.y - min.y) * Catalogue[id].body,
                    Across = Mathf.Min(1f, (max.x - min.x) / (Mathf.Max(max.x - min.x, max.y - min.y) * Catalogue[id].body)),
                });
            }
            if (found.Count < Catalogue.Length) {
                Logger.LogWarning($"Only {found.Count} of {Catalogue.Length} shield styles were found among the game's items.");
            }
            return found;
        }

        private static List<Style> Offered(int level) => Styles.Where(s => s.Tier <= level).ToList();

        private static (Style style, int colour) Resolve(int look, int level) {
            List<Style> offered = Offered(level);
            if (offered.Count == 0) {
                return (null, 0);
            }
            Style style = look > 0 ? offered.FirstOrDefault(s => s.Id == (look - 1) / ColourBits) : null;
            if (style == null) {
                return (offered.Last(), 0);
            }
            int colour = (look - 1) % ColourBits;
            return (style, colour < style.Colours ? colour : 0);
        }

        private static int Encode(Style style, int colour) => 1 + style.Id * ColourBits + colour;

        // The look after `look`: the next shield a row of this tier offers, or with `colour` its next colour.
        internal static int Next(int look, int level, bool colour) {
            (Style style, int current) = Resolve(look, level);
            if (style == null) {
                return look;
            }
            if (colour) {
                return Encode(style, (current + 1) % style.Colours);
            }
            List<Style> offered = Offered(level);
            return Encode(offered[(offered.IndexOf(style) + 1) % offered.Count], 0);
        }

        internal static string Describe(int look, int level) {
            (Style style, int colour) = Resolve(look, level);
            return style == null ? "" : $"{style.Name}, $sb_shield_colour {colour + 1} / {style.Colours}";
        }

        // How wide the shield a row shows is, as a share of the row's shield size; the row spaces its shields by it.
        internal static float Across(int look, int level) => Ready ? Resolve(look, level).style?.Across ?? 1f : 1f;

        internal static (int style, int colour) Chosen(int look, int level) {
            (Style style, int colour) = Resolve(look, level);
            return (style?.Id ?? -1, colour);
        }

        // One mesh for every row of one look, and the rows that could not be joined, to be shown a shield at a time.
        internal static (List<(Mesh mesh, Material[] materials)> joined, List<(List<ShieldSpot> spots, int look, int level)> loose) Join(List<(List<ShieldSpot> spots, int look, int level)> rows) {
            List<(Mesh, Material[])> joined = new List<(Mesh, Material[])>();
            List<(List<ShieldSpot>, int, int)> loose = new List<(List<ShieldSpot>, int, int)>();
            foreach (var group in rows.GroupBy(r => Resolve(r.look, r.level))) {
                (Style style, int colour) = group.Key;
                if (style == null) {
                    continue;
                }
                Mesh readable = Readable(style);
                if (readable == null) {
                    loose.AddRange(group);
                    continue;
                }
                List<Matrix4x4> placements = group.SelectMany(r => r.spots).Select(spot => {
                    (Vector3 position, Quaternion rotation, float scale) = Place(style, spot, Vector3.zero);
                    return Matrix4x4.TRS(position, rotation, Vector3.one * scale);
                }).ToList();
                Mesh mesh = Copies(readable, placements, $"sb_shields_{style.Id}_{colour}");
                mesh.UploadMeshData(true);
                joined.Add((mesh, Paint(style, colour)));
            }
            return (joined, loose);
        }

        // One mesh with a submesh for each of `source`'s, holding a copy of it at each placement.
        private static Mesh Copies(Mesh source, List<Matrix4x4> placements, string name) {
            Mesh[] parts = new Mesh[source.subMeshCount];
            for (int s = 0; s < parts.Length; s++) {
                parts[s] = new Mesh { indexFormat = IndexFormat.UInt32 };
                parts[s].CombineMeshes(placements.Select(m => new CombineInstance { mesh = source, subMeshIndex = s, transform = m }).ToArray(), true, true);
            }
            if (parts.Length == 1) {
                parts[0].name = name;
                return parts[0];
            }
            Mesh joined = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            joined.CombineMeshes(parts.Select(p => new CombineInstance { mesh = p, transform = Matrix4x4.identity }).ToArray(), false, false);
            foreach (Mesh part in parts) {
                Object.Destroy(part);
            }
            return joined;
        }

        // A copy of the style's mesh that can be read. Most of the game's shield meshes are kept on the GPU only,
        // so their buffers are read back from it once and copied byte for byte. A dedicated server has no GPU to
        // read from, and draws nothing anyway.
        private static Mesh Readable(Style style) {
            if (style.Readable != null || style.ReadFailed) {
                return style.Readable;
            }
            Mesh source = style.Mesh;
            if (source.isReadable) {
                return style.Readable = source;
            }
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) {
                style.ReadFailed = true;
                return null;
            }
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontNotifyMeshUsers;
            Mesh copy = new Mesh { name = $"{source.name}_sb" };
            try {
                copy.SetVertexBufferParams(source.vertexCount, source.GetVertexAttributes());
                for (int stream = 0; stream < source.vertexBufferCount; stream++) {
                    using (GraphicsBuffer buffer = source.GetVertexBuffer(stream)) {
                        byte[] data = new byte[buffer.count * buffer.stride];
                        buffer.GetData(data);
                        copy.SetVertexBufferData(data, 0, 0, data.Length, stream, quiet);
                    }
                }
                using (GraphicsBuffer buffer = source.GetIndexBuffer()) {
                    copy.SetIndexBufferParams(buffer.count, source.indexFormat);
                    if (source.indexFormat == IndexFormat.UInt16) {
                        ushort[] indices = new ushort[buffer.count];
                        buffer.GetData(indices);
                        copy.SetIndexBufferData(indices, 0, 0, indices.Length, quiet);
                    } else {
                        uint[] indices = new uint[buffer.count];
                        buffer.GetData(indices);
                        copy.SetIndexBufferData(indices, 0, 0, indices.Length, quiet);
                    }
                }
                copy.subMeshCount = source.subMeshCount;
                for (int s = 0; s < source.subMeshCount; s++) {
                    copy.SetSubMesh(s, source.GetSubMesh(s), quiet);
                }
                copy.bounds = source.bounds;
                return style.Readable = copy;
            } catch (System.Exception e) {
                Logger.LogWarning($"Could not read back the {style.Name} mesh, so its shields are drawn one at a time: {e.Message}");
                Object.Destroy(copy);
                style.ReadFailed = true;
                return null;
            }
        }

        // Where a shield hangs at `spot`, moved by `offset`, and how much its mesh is scaled.
        private static (Vector3 position, Quaternion rotation, float scale) Place(Style style, ShieldSpot spot, Vector3 offset) {
            float scale = spot.Diameter / style.Size;
            Quaternion facing = Quaternion.LookRotation(spot.Normal, spot.Up);
            return (spot.Back + offset - facing * (style.Back * scale), facing * style.Facing, scale);
        }

        // Hangs a shield at each spot under `parent`, reusing the shields already there; `offset` moves the
        // spots from the model's frame into the parent's.
        internal static void Show(Transform parent, IReadOnlyList<ShieldSpot> spots, int look, int level, Vector3 offset, int layer) {
            (Style style, int colour) = Resolve(look, level);
            int count = style == null ? 0 : spots.Count;
            for (int i = parent.childCount - 1; i >= count; i--) {
                Object.Destroy(parent.GetChild(i).gameObject);
            }
            for (int i = 0; i < count; i++) {
                GameObject shield;
                if (i < parent.childCount) {
                    shield = parent.GetChild(i).gameObject;
                } else {
                    shield = new GameObject("sb_shield") { layer = layer };
                    shield.transform.SetParent(parent, false);
                    shield.AddComponent<MeshFilter>();
                    shield.AddComponent<MeshRenderer>();
                }
                (Vector3 position, Quaternion rotation, float scale) = Place(style, spots[i], offset);
                shield.transform.localRotation = rotation;
                shield.transform.localScale = Vector3.one * scale;
                shield.transform.localPosition = position;
                shield.GetComponent<MeshFilter>().sharedMesh = style.Mesh;
                shield.GetComponent<MeshRenderer>().sharedMaterials = Paint(style, colour);
            }
        }

        // The game paints all of a shield's colours into one texture and picks one with `_Style`.
        private static Material[] Paint(Style style, int colour) {
            if (painted.TryGetValue((style.Id, colour), out Material[] materials)) {
                return materials;
            }
            materials = style.Materials.Select(m => {
                Material copy = new Material(m) { name = $"{m.name}_sb{colour}" };
                copy.SetFloat(StyleProperty, colour);
                return copy;
            }).ToArray();
            painted[(style.Id, colour)] = materials;
            return materials;
        }
    }
}
