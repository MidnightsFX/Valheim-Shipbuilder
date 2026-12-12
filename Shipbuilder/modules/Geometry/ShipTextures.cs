using Jotunn.Utils;
using Shipbuilder.modules.Tiers;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Shipbuilder.modules.Geometry {

    // The ship textures drawn by tools/TextureGen, embedded in the mod. Each tier's planks and timber follow its
    // wood and its fittings its reinforcement, as ShipTiers.yaml names them; a wood or metal this set has no
    // texture for falls back to the default tier's at that level.
    internal static class ShipTextures {
        private static readonly string[] WoodByLevel = { "wood", "finewood", "elderbark", "roundlog", "finewood", "yggdrasil", "blackwood", "frostwood" };
        private static readonly string[] MetalByLevel = { "iron", "bronze", "iron", "silver", "blackmetal", "eitr", "flametal", "bloodgold" };
        private static readonly Dictionary<string, string> WoodByItem = new Dictionary<string, string> {
            ["Wood"] = "wood", ["FineWood"] = "finewood", ["ElderBark"] = "elderbark", ["RoundLog"] = "roundlog",
            ["YggdrasilWood"] = "yggdrasil", ["Blackwood"] = "blackwood", ["Frostwood"] = "frostwood",
        };
        private static readonly Dictionary<string, string> MetalByItem = new Dictionary<string, string> {
            ["BronzeNails"] = "bronze", ["Bronze"] = "bronze", ["IronNails"] = "iron", ["Iron"] = "iron", ["Silver"] = "silver",
            ["BlackMetal"] = "blackmetal", ["Eitr"] = "eitr", ["FlametalNew"] = "flametal", ["Flametal"] = "flametal", ["Gold"] = "bloodgold",
        };
        private static readonly Dictionary<string, float> Gloss = new Dictionary<string, float> {
            ["bronze"] = 0.6f, ["iron"] = 0.45f, ["silver"] = 0.8f, ["blackmetal"] = 0.4f, ["eitr"] = 0.6f, ["flametal"] = 0.8f, ["bloodgold"] = 0.85f,
        };
        private static readonly Dictionary<string, Texture2D> loaded = new Dictionary<string, Texture2D>();

        internal static int Loaded => loaded.Count;

        internal static void Init() {
            const string prefix = "Shipbuilder.Assets.Textures.";
            foreach (string resource in typeof(ShipTextures).Assembly.GetManifestResourceNames()) {
                if (resource.StartsWith(prefix) == false || resource.EndsWith(".png") == false) {
                    continue;
                }
                string name = resource.Substring(prefix.Length, resource.Length - prefix.Length - 4);
                using (Stream stream = typeof(ShipTextures).Assembly.GetManifestResourceStream(resource))
                using (MemoryStream bytes = new MemoryStream()) {
                    stream.CopyTo(bytes);
                    // Normal maps hold directions, not colours, so they must not be read as sRGB.
                    Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, name.EndsWith("_n")) {
                        name = name, wrapMode = name.StartsWith("sb_sail_") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4,
                    };
                    // Through Jotunn, which reaches ImageConversion by reflection: the module is built against a
                    // newer netstandard than this project can reference.
                    if (AssetUtils.LoadImage(texture, bytes.ToArray())) {
                        texture.Apply(true, true);
                        loaded[name] = texture;
                    }
                }
            }
            if (loaded.Count == 0) {
                Logger.LogWarning("No ship textures found in the mod; ships keep the game's plank texture.");
            }
        }

        internal static string Wood(int level) {
            string item = level >= 0 && level < TierRegistry.All.Count ? TierRegistry.Get(level).Wood : null;
            return item != null && WoodByItem.TryGetValue(item, out string set) ? set : WoodByLevel[Mathf.Clamp(level, 0, WoodByLevel.Length - 1)];
        }

        // Leather scraps make a patched hide sail like the raft's; every other sail cloth is woven, as the Karve's
        // and the Longship's are, whatever they were made from.
        internal static string SailCloth(int level) {
            string item = level >= 0 && level < TierRegistry.All.Count ? TierRegistry.Get(level).SailCloth : null;
            return item == "LeatherScraps" || (item == null && level <= 0) ? "hide" : "cloth";
        }

        internal static string Metal(int level) {
            string item = level >= 0 && level < TierRegistry.All.Count ? TierRegistry.Get(level).Reinforcement : null;
            return item != null && MetalByItem.TryGetValue(item, out string set) ? set : MetalByLevel[Mathf.Clamp(level, 0, MetalByLevel.Length - 1)];
        }

        // Puts the textures for `kind` at `level` on the material; false if the mod has none for it.
        internal static bool Apply(Material material, MatKind kind, int level) {
            string name;
            float tiling;
            switch (kind) {
                // Plank coordinates come from PartBuilder.StripUv, already in texture units.
                case MatKind.Wood: name = $"sb_planks_{Wood(level)}"; tiling = 1f; break;
                case MatKind.Ceramic: name = "sb_planks_ceramic"; tiling = 1f; break;
                // Beam coordinates are half a unit to the metre; a timber tile is a metre.
                case MatKind.Dark:
                case MatKind.Trim:
                case MatKind.Timber: name = $"sb_timber_{Wood(level)}"; tiling = 2f; break;
                // Fittings are measured in metres; a metal tile is a quarter of a metre, a rope tile an eighth.
                case MatKind.Metal: name = $"sb_metal_{Metal(level)}"; tiling = 4f; break;
                case MatKind.Rope: name = "sb_rope"; tiling = 8f; break;
                // SlipwayGeometry maps stone faces in texture units already.
                case MatKind.Stone: name = "sb_stone"; tiling = 1f; break;
                // A sail's texture covers it once.
                case MatKind.Sail:
                case MatKind.SailPattern: name = $"sb_sail_{SailCloth(level)}"; tiling = 1f; break;
                default: return false;
            }
            if (loaded.TryGetValue(name, out Texture2D main) == false) {
                return false;
            }
            material.SetTexture("_MainTex", main);
            material.SetTextureScale("_MainTex", new Vector2(tiling, tiling));
            material.SetTextureOffset("_MainTex", Vector2.zero);
            if (loaded.TryGetValue(name + "_n", out Texture2D normals) && material.HasProperty("_BumpMap")) {
                material.SetTexture("_BumpMap", normals);
                material.SetTextureScale("_BumpMap", new Vector2(tiling, tiling));
                material.SetTextureOffset("_BumpMap", Vector2.zero);
                material.EnableKeyword("_NORMALMAP");
                if (material.HasProperty("_BumpScale")) {
                    material.SetFloat("_BumpScale", 1f);
                }
            }
            if (kind == MatKind.Ceramic && material.HasProperty("_Glossiness")) {
                material.SetFloat("_Glossiness", 0.55f);
            }
            if (kind == MatKind.Metal && material.HasProperty("_Glossiness") && Gloss.TryGetValue(Metal(level), out float gloss)) {
                material.SetFloat("_Glossiness", gloss);
            }
            return true;
        }
    }
}
