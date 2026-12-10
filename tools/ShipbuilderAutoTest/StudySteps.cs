using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using Shipbuilder.modules.Ships;
using Shipbuilder.modules.Slipways;
using Shipbuilder.modules.Tiers;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using ValheimAutoTest;
using static ShipbuilderAutoTest.ShipSteps;

namespace ShipbuilderAutoTest {

    // Not a test: with -Variables @{ VALHEIM_TEST_SB_STUDY = '1' } a run lines the vanilla boats up bow to stern
    // beside a Meadows and a Deep North ship, logs how each one sits in the water and photographs them, then
    // shows every other tier's ship off the lineup and a ship of mixed tiers on the slipway.
    internal static class StudySteps {
        internal static bool Enabled => AutoTest.SettingOn("SB_STUDY");

        // Bow to stern along the shore, each with room for the longest boat of its kind.
        private static readonly (string key, string label, float room)[] Lineup = {
            ("Raft", "Raft", 9f), ("Karve", "Karve", 12f), ("Meadows", "Shipbuilder Meadows", 11f),
            ("VikingShip", "Longship", 24f), ("VikingShip_Ashlands", "Drakkar", 37f), ("DeepNorth", "Shipbuilder Deep North", 41f),
        };
        private const float Gap = 6f;

        internal static IEnumerator Run() {
            Player player = Player.m_localPlayer;
            // From the world's centre rather than where the last run left the player, so every run studies the
            // boats in the same water.
            float total = Lineup.Sum(b => b.room) + Gap * (Lineup.Length - 1);
            Vector3 at = default, sea = default, along = default, center = default;
            List<Vector3> tried = new List<Vector3>();
            bool found = false;
            while (found == false && tried.Count < 10
                && FindShore(Vector3.zero, 20f, 64f, 5f, 3.5f, tried.Count > 0 ? tried[tried.Count - 1] : (Vector3?)null, out at, out sea)
                && tried.All(t => Vector3.Distance(t, at) > 80f)) {
                tried.Add(at);
                along = new Vector3(sea.z, 0f, -sea.x);
                found = OpenWater(at, sea, along, total * 0.5f + 6f, out center);
            }
            if (found == false) {
                AutoTest.Fail($"no shore with deep water for the Great Slipway and open water {total:0} m long off it");
                yield break;
            }
            yield return Arrive(at - sea * 24f + Vector3.up * 3f, at);
            AutoTest.RunCommand("tod 0.45");
            AutoTest.RunCommand("env Clear");
            EnvMan.instance.SetDebugWind(0f, 0f);
            ClearAround(at, 40f);
            ClearShipbuilder(at, 60f);
            yield return new WaitForSeconds(1f);
            if (ZoneSystem.instance.GetGroundHeight(at, out float ground)) {
                at.y = ground;
            }
            GameObject placed = Object.Instantiate(ZNetScene.instance.GetPrefab(Slipway.GreatPrefabName), at, Quaternion.LookRotation(sea));
            placed.GetComponent<Piece>().SetCreator(player.GetPlayerID(), Splatform.PlatformManager.DistributionPlatform.LocalUser.PlatformUserID);
            yield return new WaitForSeconds(1f);
            Slipway great = placed.GetComponent<Slipway>();

            AutoTest.Log($"study: shore at {at:F1}, sea towards {sea:F2}, boats in a row {total:0} m long centred at {center:F1}");
            // Earlier runs' boats float out where the lineup goes, out of reach of the shore's clearing. Only boats:
            // the slipway just placed on the shore is within reach too.
            foreach (Ship old in Object.FindObjectsByType<Ship>(FindObjectsSortMode.None).Where(b => Vector3.Distance(b.transform.position, center) < total * 0.5f + 25f)) {
                ZNetView nview = old.GetComponent<ZNetView>();
                if (nview != null && nview.IsValid()) {
                    nview.ClaimOwnership();
                    ZNetScene.instance.Destroy(old.gameObject);
                }
            }
            Dictionary<string, Vector3> slots = new Dictionary<string, Vector3>();
            float s = -total * 0.5f;
            foreach ((string key, string _, float room) in Lineup) {
                slots[key] = center + along * (s + room * 0.5f);
                s += room + Gap;
            }
            Quaternion facing = Quaternion.LookRotation(along);

            List<(string label, Rigidbody body)> boats = new List<(string, Rigidbody)>();
            foreach ((string key, string label, float _) in Lineup.Where(b => b.label.StartsWith("Shipbuilder"))) {
                List<Rigidbody> launched = new List<Rigidbody>();
                yield return BuildAndLaunch(great, key, label, launched);
                if (launched.Count > 0) {
                    Park(launched[0], slots[key], facing);
                    boats.Add((label, launched[0]));
                }
            }
            foreach ((string key, string label, float _) in Lineup.Where(b => b.label.StartsWith("Shipbuilder") == false)) {
                GameObject boat = Object.Instantiate(ZNetScene.instance.GetPrefab(key), slots[key] + Vector3.up, facing);
                boats.Add((label, boat.GetComponent<Rigidbody>()));
            }
            // A ship outside the player's active area loses its owner and stops moving, so each boat settles with
            // the player beside it.
            foreach ((string label, Rigidbody body) in boats) {
                yield return Arrive(body.position - sea * 25f + Vector3.up * 6f, body.position);
                yield return new WaitForSeconds(10f);
                yield return Measure(label, body);
            }

            if (player.InDebugFlyMode() == false) {
                AutoTest.RunCommand("fly");
            }
            yield return Shot(center - sea * 75f + Vector3.up * 22f, center, "study lineup");
            foreach ((string label, Rigidbody body) in boats) {
                Vector3 c = body.worldCenterOfMass;
                float length = Lineup.First(b => b.label == label).room;
                yield return Shot(c - sea * (length * 0.8f + 5f) + Vector3.up * 1.5f, c, $"study {label} side");
                yield return Cost(label, body);
                yield return Shot(c - sea * (length * 0.55f + 4f) - along * (length * 0.5f) + Vector3.up * (length * 0.3f + 4f), c, $"study {label} quarter");
                yield return Shot(c - sea * (length * 0.2f + 2f) + Vector3.up * (length * 0.5f + 6f), c, $"study {label} top");
                if (label.StartsWith("Shipbuilder")) {
                    yield return BowShot(label, body, -sea, along);
                    yield return Closeups(label, body, -sea);
                }
            }

            // High waves show whether the sea is drawn inside a hull.
            AutoTest.RunCommand("env ThunderStorm");
            EnvMan.instance.SetDebugWind(Quaternion.LookRotation(sea).eulerAngles.y, 1f);
            yield return new WaitForSeconds(15f);
            foreach ((string label, Rigidbody body) in boats) {
                Vector3 c = body.worldCenterOfMass;
                float length = Lineup.First(b => b.label == label).room;
                yield return Shot(c - sea * (length * 0.3f + 4f) - along * (length * 0.3f) + Vector3.up * (length * 0.15f + 4f), c, $"study {label} storm");
            }
            foreach ((string label, Rigidbody body) in boats.Where(b => b.label.StartsWith("Shipbuilder"))) {
                GameObject mask = body.transform.Find(BakedShip.MaskName)?.gameObject;
                Vector3 c = body.worldCenterOfMass;
                float length = Lineup.First(b => b.label == label).room;
                Vector3 deck = c + Vector3.up * 1.6f - along * (length * 0.3f);
                foreach (bool on in new[] { true, false }) {
                    mask?.SetActive(on);
                    yield return Shot(deck, c + along * (length * 0.2f), $"study {label} storm deck{(on ? "" : " without mask")}");
                }
                mask?.SetActive(true);
            }
            AutoTest.RunCommand("env Clear");
            EnvMan.instance.SetDebugWind(0f, 0f);
            yield return new WaitForSeconds(10f);

            // Seaward of the lineup, photographed from the sea with the lineup behind.
            Vector3 show = center + sea * 32f;
            foreach (string key in TierRegistry.Keys.Where(k => Lineup.All(b => b.key != k))) {
                string label = $"Shipbuilder {key}";
                List<Rigidbody> launched = new List<Rigidbody>();
                yield return BuildAndLaunch(great, key, label, launched);
                if (launched.Count == 0) {
                    continue;
                }
                Rigidbody body = launched[0];
                Park(body, show, facing);
                yield return Arrive(body.position + sea * 25f + Vector3.up * 6f, body.position);
                yield return new WaitForSeconds(8f);
                ShipModel model = body.GetComponent<BakedShip>().Model;
                float length = model.BowTip - model.SternTip;
                Vector3 c = body.worldCenterOfMass;
                yield return Shot(c + sea * (length * 0.8f + 5f) + Vector3.up * 1.5f, c, $"study {label} side");
                yield return Cost(label, body);
                yield return Shot(c + sea * (length * 0.55f + 4f) + along * (length * 0.5f) + Vector3.up * (length * 0.3f + 4f), c, $"study {label} quarter");
                yield return BowShot(label, body, sea, along);
                yield return Closeups(label, body, sea);
                ZNetView nview = body.GetComponent<ZNetView>();
                nview.ClaimOwnership();
                ZNetScene.instance.Destroy(body.gameObject);
                yield return new WaitForSeconds(1f);
            }
            yield return Mixed(great);

            EnvMan.instance.ResetDebugWind();
            AutoTest.RunCommand("resetenv");
            AutoTest.RunCommand("fly");
        }

        internal static IEnumerator BuildAndLaunch(Slipway great, string key, string label, List<Rigidbody> launched, System.Func<IEnumerator> onSlipway = null) {
            yield return MoveTo(great.transform.TransformPoint(-10f, 2f, 0f), great.transform.TransformPoint(0f, 0f, 20f), false);
            AutoTest.RunCommand($"sb-test-build {key}");
            yield return new WaitForSeconds(3f);
            if (onSlipway != null) {
                yield return onSlipway();
                yield return MoveTo(great.transform.TransformPoint(-10f, 2f, 0f), great.transform.TransformPoint(0f, 0f, 20f), false);
            }
            HashSet<BakedShip> before = new HashSet<BakedShip>(BakedShip.Instances);
            AutoTest.RunCommand("sb-launch");
            float until = Time.time + 15f;
            while (BakedShip.Instances.Any(b => before.Contains(b) == false && b.Model != null) == false && Time.time < until) {
                yield return new WaitForSeconds(0.25f);
            }
            BakedShip ship = BakedShip.Instances.FirstOrDefault(b => before.Contains(b) == false);
            if (ship == null) {
                AutoTest.Fail($"the {label} ship did not launch");
                yield break;
            }
            until = Time.time + 40f;
            while (ship != null && ship.Sliding && Time.time < until) {
                yield return new WaitForSeconds(0.25f);
            }
            launched.Add(ship.GetComponent<Rigidbody>());
        }

        // The bow from ahead and to one side, from `toward` (a direction off the ship's side).
        private static IEnumerator BowShot(string label, Rigidbody body, Vector3 toward, Vector3 along) {
            ShipModel model = body.GetComponent<BakedShip>()?.Model;
            if (model == null) {
                yield break;
            }
            float top = HullMath.EndTop(model, true);
            Vector3 bow = body.transform.TransformPoint(0f, top * 0.75f, model.BowTip);
            float back = top * 0.9f + 2f;
            yield return Shot(bow + along * back + toward * (back * 0.8f) + Vector3.up * (top * 0.2f), bow - along * (top * 0.3f), $"study {label} bow");
        }

        // Near the hull side and over the deck, from `toward` (a direction off the ship's side), by day and by night,
        // to show the textures.
        private static IEnumerator Closeups(string label, Rigidbody body, Vector3 toward) {
            ShipModel model = body.GetComponent<BakedShip>()?.Model;
            if (model == null) {
                yield break;
            }
            float s = Vector3.Dot(body.transform.right, toward) >= 0f ? 1f : -1f;
            float half = model.Of(PartRole.Rib).Select(r => r.HalfBeam).DefaultIfEmpty(1.5f).Max();
            float length = model.BowTip - model.SternTip;
            float top = model.Outline(model.Mid).Last().y;
            float deck = model.DeckAt(model.Mid);
            Vector3 At(float x, float y, float z) => body.transform.TransformPoint(x, y, z);
            Vector3 hullFrom = At(s * (half + 2.2f), top + 0.2f, model.Mid + 2.5f);
            Vector3 hullAt = At(s * half, top * 0.5f, model.Mid - 1.5f);
            yield return CameraShot(hullFrom, hullAt, $"study {label} close");
            yield return CameraShot(At(0f, deck + 1.8f, model.Mid - length * 0.25f), At(0f, deck, model.Mid + length * 0.05f), $"study {label} deck");
            AutoTest.RunCommand("tod 0");
            yield return new WaitForSeconds(3f);
            yield return CameraShot(At(s * (half + length * 0.4f), top + length * 0.25f, model.Mid - length * 0.45f), At(0f, top, model.Mid), $"study {label} night");
            yield return CameraShot(hullFrom, hullAt, $"study {label} night close");
            AutoTest.RunCommand("tod 0.45");
            yield return new WaitForSeconds(3f);
        }

        // A shot from exactly `position`, with the player out of it: the game camera is switched off for the shot,
        // as it would otherwise put itself back behind the player every frame.
        internal static IEnumerator CameraShot(Vector3 position, Vector3 lookAt, string name) {
            GameCamera camera = GameCamera.instance;
            camera.enabled = false;
            camera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position));
            yield return new WaitForSeconds(0.5f);
            AutoTest.Shot(name);
            yield return null;
            camera.enabled = true;
        }

        // A Mountain ship with an Ashlands bow, a Swamp stern, a Mistlands mast and sail, and every other wide rib
        // a Swamp one, photographed on the slipway.
        private static IEnumerator Mixed(Slipway great) {
            yield return MoveTo(great.transform.TransformPoint(-10f, 2f, 0f), great.transform.TransformPoint(0f, 0f, 20f), false);
            Dictionary<PartRole, string> swaps = new Dictionary<PartRole, string> {
                [PartRole.Bow] = "SB_Bow_Ashlands", [PartRole.Stern] = "SB_Stern_Swamp", [PartRole.Mast] = "SB_Mast_Mistlands", [PartRole.Sail] = "SB_Sail_Mistlands",
            };
            Player player = Player.m_localPlayer;
            int wide = 0;
            foreach ((PartDef def, float x, float z) in Shipbuilder.modules.Parts.ReferenceShip.Plan(System.Array.IndexOf(TierRegistry.Keys, "Mountain"), great.Length)) {
                PartDef use = def;
                if (swaps.TryGetValue(def.Role, out string other)) {
                    use = PartCatalog.Get(other);
                } else if (def.Role == PartRole.Rib && def.WidthKey == "Wide" && wide++ % 2 == 1) {
                    use = PartCatalog.Get("SB_Rib_Swamp_Wide");
                }
                GameObject placed = Object.Instantiate(ZNetScene.instance.GetPrefab(use.PrefabHash), great.Anchor(z, x), great.transform.rotation);
                placed.GetComponent<Piece>().SetCreator(player.GetPlayerID(), Splatform.PlatformManager.DistributionPlatform.LocalUser.PlatformUserID);
            }
            yield return new WaitForSeconds(3f);
            ShipModel model = great.Current;
            ShipStats stats = ShipStats.Compute(model, 300);
            AutoTest.Log($"study mixed ship: {model.Parts.Count} pieces, length {stats.Length:0.0} m, problems [{string.Join(", ", stats.Problems)}]");
            yield return Shot(great.transform.TransformPoint(-22f, 7f, 2f), great.transform.TransformPoint(0f, 3f, 2f), "study mixed ship");
            yield return Shot(great.transform.TransformPoint(-9f, 8f, model.BowTip + 7f), great.transform.TransformPoint(0f, HullMath.EndTop(model, true) * 0.7f, model.BowTip), "study mixed ship bow");
            yield return Shot(great.transform.TransformPoint(-9f, 6f, model.SternTip - 6f), great.transform.TransformPoint(0f, HullMath.EndTop(model, false) * 0.7f, model.SternTip), "study mixed ship stern");
        }

        // The middle of a stretch of open water parallel to the shore, deep enough for a Drakkar along all of it.
        internal static bool OpenWater(Vector3 at, Vector3 sea, Vector3 along, float half, out Vector3 center) {
            WorldGenerator gen = WorldGenerator.instance;
            float water = ZoneSystem.instance.m_waterLevel;
            for (float d = 45f; d <= 200f; d += 5f) {
                bool deep = true;
                for (float s = -half; s <= half && deep; s += 4f) {
                    foreach (float off in new[] { -8f, 0f, 8f }) {
                        Vector3 q = at + sea * (d + off) + along * s;
                        if (gen.GetHeight(q.x, q.z) > water - 4f) {
                            deep = false;
                            break;
                        }
                    }
                }
                if (deep) {
                    center = at + sea * d;
                    center.y = water;
                    return true;
                }
            }
            center = at;
            return false;
        }

        // What a boat that floats too high may be sitting on: the first ground, rock or piece straight down.
        private static string Below(Rigidbody body) {
            int solid = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");
            foreach (RaycastHit hit in Physics.RaycastAll(body.position + Vector3.up * 30f, Vector3.down, 80f, solid).OrderBy(h => h.distance)) {
                if (hit.collider.isTrigger == false && hit.collider.attachedRigidbody != body) {
                    return $"{hit.collider.name} at {hit.point.y - ZoneSystem.instance.m_waterLevel:+0.00;-0.00} m";
                }
            }
            return "nothing";
        }

        internal static void Park(Rigidbody body, Vector3 position, Quaternion rotation) {
            body.position = position + Vector3.up;
            body.rotation = rotation;
            body.transform.SetPositionAndRotation(position + Vector3.up, rotation);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        internal static bool Skipped(Transform t, Renderer r) {
            string path = "";
            for (Transform p = t; p != null; p = p.parent) {
                path = p.name.ToLowerInvariant() + "/" + path;
            }
            string material = r.sharedMaterial != null ? r.sharedMaterial.name.ToLowerInvariant() : "";
            return r is SkinnedMeshRenderer || r.enabled == false || t.gameObject.activeInHierarchy == false
                || new[] { "sail", "cloth", "customize", "interactive", "watereffects", "surfaceeffects", "unused", "rope", "shadow", "sb_hold", "trail" }.Any(path.Contains)
                || material.Contains("sail") || material.Contains("shadow");
        }

        // Heights are from the water, averaged over a few seconds of waves; z runs from the stern to the bow.
        private static IEnumerator Measure(string label, Rigidbody body) {
            Transform t = body.transform;
            float water = 0f;
            for (int i = 0; i < 8; i++) {
                water += t.InverseTransformPoint(new Vector3(t.position.x, Floating.GetLiquidLevel(t.position), t.position.z)).y / 8f;
                yield return new WaitForSeconds(0.25f);
            }
            List<Vector3> points = new List<Vector3>();
            List<string> unreadable = new List<string>();
            string mask = "none";
            foreach (MeshFilter filter in t.GetComponentsInChildren<MeshFilter>()) {
                Renderer renderer = filter.GetComponent<Renderer>();
                Mesh mesh = filter.sharedMesh;
                if (renderer == null || mesh == null) {
                    continue;
                }
                Matrix4x4 toShip = t.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                if (renderer.sharedMaterial != null && renderer.sharedMaterial.name.ToLowerInvariant().Contains("watermask")) {
                    Bounds b = renderer.localBounds;
                    float low = toShip.MultiplyPoint3x4(b.min).y - water, high = toShip.MultiplyPoint3x4(b.max).y - water;
                    mask = $"{Mathf.Min(low, high):+0.00;-0.00} to {Mathf.Max(low, high):+0.00;-0.00} m, layer {filter.gameObject.layer}, shader {renderer.sharedMaterial.shader.name}";
                    continue;
                }
                if (Skipped(filter.transform, renderer)) {
                    continue;
                }
                if (mesh.isReadable) {
                    foreach (Vector3 v in mesh.vertices) {
                        points.Add(toShip.MultiplyPoint3x4(v));
                    }
                } else {
                    unreadable.Add(filter.name);
                    Bounds b = mesh.bounds;
                    for (int c = 0; c < 8; c++) {
                        points.Add(toShip.MultiplyPoint3x4(new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z)));
                    }
                }
            }
            if (points.Count == 0) {
                AutoTest.Log($"study {label}: nothing to measure");
                yield break;
            }
            float zMin = points.Min(p => p.z), zMax = points.Max(p => p.z), length = zMax - zMin;
            float yMin = points.Min(p => p.y) - water, yMax = points.Max(p => p.y) - water;
            float beam = points.Max(p => Mathf.Abs(p.x)) * 2f;
            Ship ship = body.GetComponent<Ship>();
            AutoTest.Log($"study {label}: length {length:0.0} m, beam {beam:0.0} m, keel {yMin:+0.00;-0.00} m, highest point {yMax:+0.00;-0.00} m, "
                + $"mass {body.mass:0}, centre of mass {body.centerOfMass:F2}, water level offset {ship?.m_waterLevelOffset:0.00}, float box {ship?.m_floatCollider?.size:F1} at {ship?.m_floatCollider?.transform.localPosition:F2}, "
                + $"water mask {mask}{(unreadable.Count > 0 ? ", bounds only for " + string.Join(", ", unreadable.Distinct()) : "")}, "
                + $"below it {Below(body)}, speed {body.linearVelocity.magnitude:0.00}");

            const int stations = 9;
            float slice = length / stations;
            List<string> rows = new List<string>();
            for (int i = 0; i < stations; i++) {
                float z = zMin + (i + 0.5f) * slice;
                List<Vector3> near = points.Where(p => Mathf.Abs(p.z - z) <= slice * 0.5f).ToList();
                float deck = DeckAt(t, body, z, yMax + water + 3f) - water;
                rows.Add(near.Count == 0 ? $"{z:0.0}: -" : $"{z - (zMin + zMax) * 0.5f:+0.0;-0.0} m: keel {near.Min(p => p.y) - water:+0.00;-0.00}, top {near.Max(p => p.y) - water:+0.00;-0.00}, half-beam {near.Max(p => Mathf.Abs(p.x)):0.00}, deck {(float.IsNaN(deck) ? "-" : deck.ToString("+0.00;-0.00"))}");
            }
            AutoTest.Log($"study {label} stations, stern to bow: {string.Join(" | ", rows)}");
        }

        // Where a player would stand at z on the centre line: the highest of the boat's own solid colliders.
        internal static float DeckAt(Transform t, Rigidbody body, float z, float above) {
            Vector3 from = t.TransformPoint(new Vector3(0f, above, z));
            float best = float.NaN;
            foreach (RaycastHit hit in Physics.RaycastAll(from, -t.up, above + 20f, ~0, QueryTriggerInteraction.Ignore)) {
                if (hit.collider.attachedRigidbody == body) {
                    float y = t.InverseTransformPoint(hit.point).y;
                    best = float.IsNaN(best) ? y : Mathf.Max(best, y);
                }
            }
            return best;
        }

        // What the boat costs to draw: its meshes, and the frame time with it filling the view from the side.
        private static IEnumerator Cost(string label, Rigidbody body) {
            int renderers = 0, vertices = 0, triangles = 0;
            foreach (MeshFilter filter in body.GetComponentsInChildren<MeshFilter>()) {
                Renderer renderer = filter.GetComponent<Renderer>();
                if (renderer != null && renderer.enabled && filter.sharedMesh != null) {
                    renderers++;
                    vertices += filter.sharedMesh.vertexCount;
                    for (int i = 0; i < filter.sharedMesh.subMeshCount; i++) {
                        triangles += (int)filter.sharedMesh.GetIndexCount(i) / 3;
                    }
                }
            }
            List<float> frames = new List<float>();
            yield return new WaitForSeconds(1f);
            for (int i = 0; i < 180; i++) {
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000f);
            }
            frames.Sort();
            AutoTest.Log($"study {label} cost: {renderers} renderers, {vertices} vertices, {triangles} triangles, frame median {frames[frames.Count / 2]:0.0} ms, 90th {frames[frames.Count * 9 / 10]:0.0} ms");
        }

        private static IEnumerator Shot(Vector3 position, Vector3 lookAt, string name) {
            yield return MoveTo(position, lookAt, false);
            yield return new WaitForSeconds(0.5f);
            AutoTest.Shot(name);
            yield return null;
        }
    }
}
