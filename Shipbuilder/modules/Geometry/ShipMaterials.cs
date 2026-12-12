using Jotunn.Managers;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // Copies of vanilla materials with the mod's own textures (ShipTextures) and each tier's colour: the plank
    // material of wooden building pieces for planks, timber and rope, the Karve's sail cloth for sails, and the
    // iron cooking grate's metal for fittings; and the stone wall's material with the mod's stone for the Great
    // Slipway. Tinted copies rather than property blocks, because hover highlighting writes and then resets the
    // colour through MaterialMan.
    // The plank material is made for buildings that never move: its colour noise and rain ripples are laid out
    // in world space, so on a ship they slide across the hull and flicker. The Karve's own material turns them
    // off and marks itself as a moving object, and the ship's copy does the same.
    internal static class ShipMaterials {
        private static Material wood;
        private static Material sail;
        private static Material metal;
        private static Material stone;
        private static readonly Dictionary<(MatKind, Color32, int), Material> cache = new Dictionary<(MatKind, Color32, int), Material>();
        // The gunwale cap is a worn, paler tone of the ship's own wood, like the Drakkar's, so it stands out
        // over the dark wale under it on light and dark woods alike.
        private static readonly Color TrimPale = new Color(1f, 0.94f, 0.84f);

        internal static void Init() {
            Material planks = PrefabManager.Instance.GetPrefab("wood_beam")?.transform.Find("new")?.GetComponent<MeshRenderer>()?.sharedMaterial;
            if (planks != null) {
                wood = Moving(planks, "sb_wood");
            }
            sail = PrefabManager.Instance.GetPrefab("Karve")?.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Select(r => r.sharedMaterial).FirstOrDefault(m => m != null && m.name.StartsWith("sail"));
            Material grate = PrefabManager.Instance.GetPrefab("piece_cookingstation_iron")?.GetComponentsInChildren<MeshRenderer>(true)
                .SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m != null && m.name.StartsWith("IronGrill"));
            if (grate != null) {
                metal = Moving(grate, "sb_metal");
            }
            Material wall = PrefabManager.Instance.GetPrefab("stone_wall_2x1")?.transform.Find("new")?.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterial;
            ShipTextures.Init();
            if (wall != null) {
                // The wall's own texture is an atlas, which cannot tile across a long stone face.
                stone = new Material(wall) { name = "sb_stone", color = Color.white };
                ShipTextures.Apply(stone, MatKind.Stone, 0);
            }
            if (wood == null || sail == null || metal == null || stone == null) {
                Logger.LogWarning($"Vanilla ship materials not found (wood {wood != null}, sail {sail != null}, metal {metal != null}, stone {stone != null}); ships will look plain.");
                Shader fallback = Shader.Find("Standard");
                wood ??= new Material(fallback);
                sail ??= new Material(fallback);
                metal ??= new Material(wood);
                stone ??= new Material(fallback) { color = Color.gray };
            }
            Carvings.Init(wood);
        }

        private static readonly Dictionary<Material, Material> moving = new Dictionary<Material, Material>();

        // A copy of a piece's material that is fit for a ship: a static piece's wobbles with the world as the ship
        // moves through it.
        internal static Material Moving(Material source, string name = null) {
            if (source == null) {
                return null;
            }
            if (name == null && moving.TryGetValue(source, out Material copy)) {
                return copy;
            }
            copy = new Material(source) { name = name ?? $"{source.name}_sb" };
            SetFloat(copy, "_MoveableObject", 1f, "_MOVEABLEOBJECT_ON");
            SetFloat(copy, "_ValueNoise", 0f, "_VALUENOISE_ON");
            SetFloat(copy, "_ValueNoiseVertex", 0f, "_VALUENOISEVERTEX_ON");
            SetFloat(copy, "_RippleDistance", 0f, null);
            if (name == null) {
                moving[source] = copy;
            }
            return copy;
        }

        private static void SetFloat(Material material, string property, float value, string keyword) {
            if (material.HasProperty(property)) {
                material.SetFloat(property, value);
            }
            if (keyword != null) {
                if (value != 0f) {
                    material.EnableKeyword(keyword);
                } else {
                    material.DisableKeyword(keyword);
                }
            }
        }

        internal static Material Get(MatKind kind, PartGeometry geometry) => Get(kind, geometry.Tint(kind), geometry.Level);

        // `level` is the tier whose textures the material takes.
        internal static Material Get(MatKind kind, Color tint, int level) {
            Color32 key = kind == MatKind.Dark ? tint * 0.62f : kind == MatKind.Trim ? Color.Lerp(tint, TrimPale, 0.42f) : tint;
            key.a = 255;
            if (cache.TryGetValue((kind, key, level), out Material material) && material != null) {
                return material;
            }
            if (kind == MatKind.ProwCarving || kind == MatKind.SternCarving) {
                Material carving = Carvings.MaterialOf(level, kind == MatKind.ProwCarving);
                if (carving != null) {
                    // A carving's colour map is grey carved detail as bright as its tier's timber, so the ship's
                    // wood colour makes it the same wood as the hull and its stem.
                    material = new Material(carving) { name = $"{carving.name}_{key.r:x2}{key.g:x2}{key.b:x2}", color = (Color)key };
                    cache[(kind, key, level)] = material;
                    return material;
                }
            }
            if (kind == MatKind.Stone) {
                cache[(kind, key, level)] = stone;
                return stone;
            }
            bool lit = kind == MatKind.Flame || kind == MatKind.Wisp;
            Material source = kind == MatKind.Sail || kind == MatKind.SailPattern ? sail : kind == MatKind.Metal || lit ? metal : wood;
            material = new Material(source) { name = $"sb_{kind}_{level}_{key.r:x2}{key.g:x2}{key.b:x2}" };
            bool textured = ShipTextures.Apply(material, kind, level);
            if (material.HasProperty("_Color")) {
                // The grate's own metal texture is a dark grey, so a tint alone would leave every metal nearly black.
                Color color = (Color)key * (source == metal && textured == false ? 2.4f : 1f);
                color.a = source.HasProperty("_Color") ? source.color.a : 1f;
                material.color = color;
            }
            if (lit) {
                // A flame or a wisp is all light, with none of the metal's grain.
                material.SetTexture("_MainTex", Texture2D.whiteTexture);
                if (material.HasProperty("_BumpMap")) {
                    material.SetTexture("_BumpMap", null);
                    material.DisableKeyword("_NORMALMAP");
                }
                material.color = (Color)key;
            }
            if (lit && material.HasProperty("_EmissionColor")) {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", (Color)key * 2.2f);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            cache[(kind, key, level)] = material;
            return material;
        }
    }
}
