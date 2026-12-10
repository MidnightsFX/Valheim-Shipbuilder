using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Tiers;
using ValheimAutoTest;

namespace ShipbuilderAutoTest {

    // Not a test: with -Variables @{ VALHEIM_TEST_SB_DUMP = '1' } a run saves the textures of the game's boats,
    // wooden building pieces and metal fittings into the run's folder and logs each material's settings, as the
    // reference the ship textures are matched against. The building pieces made from each tier wood are also
    // photographed standing in daylight.
    internal static class TextureDump {
        internal static bool Enabled => AutoTest.SettingOn("SB_DUMP");

        private static readonly string[] Prefabs = { "Raft", "Karve", "VikingShip", "cookingstation_iron", "beam", "pole", "ygg", "Ashland" };
        private static readonly string[] Maps = { "_MainTex", "_BumpMap", "_MetallicGlossMap", "_EmissionMap" };
        private static readonly string[] Woods = { "FineWood", "RoundLog", "YggdrasilWood", "Frostwood", "Blackwood" };
        // The plain timber of each wood, photographed together with the planks of the ship tiers built from it.
        private static readonly Dictionary<string, string[]> Showcase = new Dictionary<string, string[]> {
            ["FineWood"] = new[] { "Karve", "piece_table_oak", "piece_chest", "piece_bench01", "darkwood_decowall", "wood_fine_stack" },
            ["RoundLog"] = new[] { "wood_log_26", "wood_log_45", "wood_pole_log_4", "wood_wall_log", "wood_wall_log_4x0.5", "wood_core_stack" },
            ["YggdrasilWood"] = new[] { "wood_yggdrasil_stack", "piece_dvergr_wood_wall", "dvergrprops_wood_stair", "piece_dvergr_stake_wall", "piece_sapcollector", "piece_dvergr_pole" },
            ["Frostwood"] = new[] { "stave_beam_4m", "stave_beam_2m", "stave_pole_4m", "stave_wall_2x2", "stave_deco_beam_2m", "stave_deco_wall_2x2", "stave_deco_pole_2m", "scale_wall_2x2", "piece_table_runed", "wood_frost_stack" },
            ["Blackwood"] = new[] { "ashwood_beam_2m", "ashwood_pole_2m", "ashwood_wall_2x2", "ashwood_decowall_2x2", "ashwood_floor_2x2", "blackwood_stack" },
        };
        private static readonly Dictionary<string, int[]> TiersOf = new Dictionary<string, int[]> {
            ["FineWood"] = new[] { 1, 4 }, ["RoundLog"] = new[] { 3 }, ["YggdrasilWood"] = new[] { 5 }, ["Frostwood"] = new[] { 7 }, ["Blackwood"] = new[] { 6 },
        };

        internal static IEnumerator Run() {
            string folder = Path.Combine(AutoTest.ShotDir, "textures");
            Directory.CreateDirectory(folder);
            AutoTest.Log($"colour space {QualitySettings.activeColorSpace}");
            HashSet<Material> seen = new HashSet<Material>();
            HashSet<Texture> saved = new HashSet<Texture>();
            foreach (GameObject prefab in ZNetScene.instance.m_prefabs.Where(p => p != null).OrderBy(p => p.name)) {
                Piece piece = prefab.GetComponent<Piece>();
                string wood = piece == null ? null : Woods.FirstOrDefault(w => piece.m_resources.Any(r => r.m_resItem != null && r.m_resItem.name == w));
                if (wood != null) {
                    AutoTest.Log($"{wood} piece {prefab.name}: {string.Join(", ", piece.m_resources.Where(r => r.m_resItem != null).Select(r => $"{r.m_amount} {r.m_resItem.name}"))}");
                }
                bool named = wood != null || Prefabs.Any(n => prefab.name.IndexOf(n, System.StringComparison.OrdinalIgnoreCase) >= 0);
                foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true)) {
                    foreach (Material material in renderer.sharedMaterials) {
                        if (material == null || seen.Contains(material)) {
                            continue;
                        }
                        if (named == false && material.name.IndexOf("wood", System.StringComparison.OrdinalIgnoreCase) < 0) {
                            continue;
                        }
                        seen.Add(material);
                        List<string> parts = new List<string> { $"{prefab.name}/{renderer.name}: {material.name} ({material.shader.name})" };
                        if (material.HasProperty("_Color")) {
                            parts.Add("colour #" + ColorUtility.ToHtmlStringRGBA(material.color));
                        }
                        foreach (string property in new[] { "_Glossiness", "_Metallic", "_BumpScale" }) {
                            if (material.HasProperty(property)) {
                                parts.Add($"{property} {material.GetFloat(property).ToString("0.##", CultureInfo.InvariantCulture)}");
                            }
                        }
                        foreach (string map in Maps.Where(material.HasProperty)) {
                            Texture texture = material.GetTexture(map);
                            if (texture == null) {
                                continue;
                            }
                            Vector2 scale = material.GetTextureScale(map);
                            parts.Add($"{map} {texture.name} {texture.width}x{texture.height} scale {scale.x:0.##},{scale.y:0.##}");
                            if (saved.Add(texture)) {
                                Save(texture, Path.Combine(folder, $"{texture.name}_{texture.width}.png"), map == "_BumpMap");
                            }
                        }
                        AutoTest.Log(string.Join(", ", parts));
                    }
                }
                yield return null;
            }
            AutoTest.Log($"saved {saved.Count} textures from {seen.Count} materials");

            AutoTest.RunCommand("tod 0.45");
            AutoTest.RunCommand("env Clear");
            yield return new WaitForSeconds(5f);
            // High above the shore with the sun behind the camera, so the pieces are lit from the front against the sky.
            Player player = Player.m_localPlayer;
            Vector3 sun = RenderSettings.sun != null ? RenderSettings.sun.transform.forward : player.transform.forward;
            Vector3 forward = Vector3.ProjectOnPlane(sun, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            Vector3 origin = player.transform.position + forward * 10f + Vector3.up * 25f;
            foreach (KeyValuePair<string, string[]> wood in Showcase) {
                List<GameObject> shown = new List<GameObject>();
                int i = 0;
                foreach (string name in wood.Value) {
                    GameObject prefab = ZNetScene.instance.GetPrefab(name);
                    if (prefab == null) {
                        AutoTest.Log($"no prefab {name}");
                        continue;
                    }
                    foreach (Renderer renderer in prefab.GetComponentsInChildren<Renderer>(true).Where(r => Shown(prefab.transform, r.transform))) {
                        AutoTest.Log($"{wood.Key} showcase {name}/{renderer.name}: {string.Join(", ", renderer.sharedMaterials.Where(m => m != null).Select(m => $"{m.name} #{(m.HasProperty("_Color") ? ColorUtility.ToHtmlStringRGB(m.color) : "-")} {(m.HasProperty("_MainTex") && m.mainTexture != null ? m.mainTexture.name : "-")}"))}");
                    }
                    Vector3 at = origin + right * ((i % 5 - 2f) * 3.6f) + Vector3.up * (i / 5 * -3.6f);
                    shown.Add(VisualCopy(prefab, at, Quaternion.LookRotation(-forward)));
                    i++;
                }
                foreach (int level in TiersOf[wood.Key]) {
                    Vector3 at = origin + right * ((i % 5 - 2f) * 3.6f) + Vector3.up * (i / 5 * -3.6f);
                    shown.Add(Planks(level, at, forward));
                    i++;
                }
                yield return new WaitForSeconds(1f);
                yield return Photo(origin - forward * 12f + Vector3.up * 1f, origin - Vector3.up * 1.8f, $"pieces {wood.Key}");
                yield return Photo(origin - forward * 4.5f + right * -5.4f, origin + right * -5.4f - Vector3.up * 0.5f, $"pieces {wood.Key} close");
                shown.ForEach(Object.Destroy);
            }
        }

        // A 2 m by 1 m panel showing the whole planks texture of a tier (two hull planks, the top plank and a deck
        // board, each 2 m long), with a timber beam along its foot.
        private static GameObject Planks(int level, Vector3 at, Vector3 forward) {
            ShipTier tier = TierRegistry.Get(level);
            Color wood = TierRegistry.ParseColor(tier.WoodColor, Color.white);
            GameObject panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panel.name = $"sb_dump_planks_{tier.Key}";
            Object.Destroy(panel.GetComponent<Collider>());
            panel.transform.SetPositionAndRotation(at, Quaternion.LookRotation(forward));
            panel.transform.localScale = new Vector3(2f, 1f, 1f);
            panel.GetComponent<MeshRenderer>().sharedMaterial = ShipMaterials.Get(MatKind.Wood, wood, level);
            GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(beam.GetComponent<Collider>());
            beam.transform.SetParent(panel.transform, false);
            beam.transform.localPosition = new Vector3(0f, -0.62f, 0f);
            beam.transform.localScale = new Vector3(1f, 0.2f, 0.2f);
            beam.GetComponent<MeshRenderer>().sharedMaterial = ShipMaterials.Get(MatKind.Dark, wood, level);
            return panel;
        }

        // The prefab's visible meshes alone, without its network view, wear or support, so it can float anywhere.
        private static GameObject VisualCopy(GameObject prefab, Vector3 position, Quaternion rotation) {
            GameObject copy = new GameObject("sb_dump_" + prefab.name);
            LODGroup lods = prefab.GetComponentInChildren<LODGroup>(true);
            HashSet<Renderer> nearest = lods == null ? null : new HashSet<Renderer>(lods.GetLODs().FirstOrDefault().renderers ?? new Renderer[0]);
            foreach (MeshRenderer renderer in prefab.GetComponentsInChildren<MeshRenderer>(true)) {
                MeshFilter filter = renderer.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null || renderer.enabled == false || Shown(prefab.transform, renderer.transform) == false
                    || (nearest != null && nearest.Count > 0 && lods.GetLODs().Any(l => l.renderers.Contains(renderer)) && nearest.Contains(renderer) == false)) {
                    continue;
                }
                Matrix4x4 local = prefab.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                GameObject part = new GameObject(renderer.name);
                part.transform.SetParent(copy.transform, false);
                part.transform.localPosition = local.GetColumn(3);
                part.transform.localRotation = local.rotation;
                part.transform.localScale = local.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                part.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            }
            copy.transform.SetPositionAndRotation(position, rotation);
            return copy;
        }

        // Pieces keep their worn and broken looks as inactive children.
        private static bool Shown(Transform root, Transform t) {
            for (; t != null && t != root; t = t.parent) {
                if (t.gameObject.activeSelf == false) {
                    return false;
                }
            }
            return true;
        }

        private static IEnumerator Photo(Vector3 position, Vector3 lookAt, string name) {
            GameCamera camera = GameCamera.instance;
            camera.enabled = false;
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position));
            yield return new WaitForSeconds(0.5f);
            AutoTest.Shot(name);
            yield return null;
            camera.enabled = true;
        }

        // Game textures are not readable, so each is drawn into a render texture and read back from there.
        private static void Save(Texture texture, string path, bool linear) {
            RenderTexture target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32,
                linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            Graphics.Blit(texture, target);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            Texture2D copy = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            File.WriteAllBytes(path, copy.EncodeToPNG());
            Object.Destroy(copy);
        }
    }
}
