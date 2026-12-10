using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Ships;
using Shipbuilder.modules.Slipways;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEngine;
using ValheimAutoTest;
using static ShipbuilderAutoTest.ShipSteps;

namespace ShipbuilderAutoTest {

    // Not a test: with -Variables @{ VALHEIM_TEST_SB_ANATOMY = '1' } a run logs how the game's boats are put
    // together (meshes, colliders, seats, hold-on points, helm and ladders, in the boat's own frame) and the
    // camera's settings, then floats the Karve, Longship and Drakkar beside two of our ships and photographs each
    // one's bow, stern, inside and side up close, a player hanging on to its bow, and the view from its helm
    // towards the horizon.
    internal static class AnatomySteps {
        internal static bool Enabled => AutoTest.SettingOn("SB_ANATOMY");

        private static readonly (string key, string label, float room, bool ours)[] Boats = {
            ("Karve", "Karve", 12f, false), ("VikingShip", "Longship", 24f, false), ("VikingShip_Ashlands", "Drakkar", 37f, false),
            ("Mistlands", "Shipbuilder Mistlands", 33f, true), ("DeepNorth", "Shipbuilder Deep North", 41f, true),
        };
        private const float Gap = 6f;

        internal static IEnumerator Run() {
            GameCamera camera = GameCamera.instance;
            List<string> fields = new List<string>();
            foreach (FieldInfo f in typeof(GameCamera).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)) {
                object value = f.GetValue(camera);
                if (value is float || value is Vector3 || value is bool) {
                    fields.Add($"{f.Name} {Format(value)}");
                } else if (value is LayerMask mask) {
                    fields.Add($"{f.Name} [{string.Join(", ", Enumerable.Range(0, 32).Where(l => (mask.value & (1 << l)) != 0).Select(LayerMask.LayerToName))}]");
                }
            }
            AutoTest.Log($"anatomy camera: {string.Join(", ", fields)}");
            foreach (GameObject prefab in ZNetScene.instance.m_prefabs.Where(p => p != null && p.GetComponent<Ship>() != null).OrderBy(p => p.name)) {
                Describe(prefab.transform, prefab.name);
                yield return null;
            }

            Player player = Player.m_localPlayer;
            float total = Boats.Sum(b => b.room) + Gap * (Boats.Length - 1);
            Vector3 at = default, sea = default, along = default, center = default;
            List<Vector3> tried = new List<Vector3>();
            bool found = false;
            while (found == false && tried.Count < 10
                && FindShore(Vector3.zero, 20f, 64f, 5f, 3.5f, tried.Count > 0 ? tried[tried.Count - 1] : (Vector3?)null, out at, out sea)
                && tried.All(t => Vector3.Distance(t, at) > 80f)) {
                tried.Add(at);
                along = new Vector3(sea.z, 0f, -sea.x);
                found = StudySteps.OpenWater(at, sea, along, total * 0.5f + 6f, out center);
            }
            if (found == false) {
                AutoTest.Fail($"no shore with open water {total:0} m long off it");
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
            foreach (Ship old in Object.FindObjectsByType<Ship>(FindObjectsSortMode.None).Where(b => Vector3.Distance(b.transform.position, center) < total * 0.5f + 25f)) {
                ZNetView nview = old.GetComponent<ZNetView>();
                if (nview != null && nview.IsValid()) {
                    nview.ClaimOwnership();
                    ZNetScene.instance.Destroy(old.gameObject);
                }
            }

            Quaternion facing = Quaternion.LookRotation(along);
            List<(string label, Rigidbody body)> boats = new List<(string, Rigidbody)>();
            float s = -total * 0.5f;
            foreach ((string key, string label, float room, bool ours) in Boats) {
                Vector3 slot = center + along * (s + room * 0.5f);
                s += room + Gap;
                if (ours) {
                    List<Rigidbody> launched = new List<Rigidbody>();
                    yield return StudySteps.BuildAndLaunch(great, key, label, launched);
                    if (launched.Count > 0) {
                        StudySteps.Park(launched[0], slot, facing);
                        boats.Add((label, launched[0]));
                    }
                } else {
                    GameObject boat = Object.Instantiate(ZNetScene.instance.GetPrefab(key), slot + Vector3.up, facing);
                    boats.Add((label, boat.GetComponent<Rigidbody>()));
                }
            }
            foreach ((string label, Rigidbody body) in boats) {
                yield return Arrive(body.position - sea * 25f + Vector3.up * 6f, body.position);
                yield return new WaitForSeconds(8f);
                if (body.GetComponent<BakedShip>() != null) {
                    Describe(body.transform, label);
                }
                yield return Photos(label, body, -sea);
                yield return HoldFastView(label, body, -sea);
                yield return HelmView(label, body);
            }
            EnvMan.instance.ResetDebugWind();
            AutoTest.RunCommand("resetenv");
        }

        // Everything in the boat's own frame: x across, y up, z towards the bow.
        private static void Describe(Transform root, string label) {
            Matrix4x4 toRoot = root.worldToLocalMatrix;
            string Path(Transform t) {
                string path = t.name;
                for (Transform p = t.parent; p != null && p != root; p = p.parent) {
                    path = p.name + "/" + path;
                }
                return path;
            }
            string Box(Transform t, Bounds b) {
                Matrix4x4 m = toRoot * t.localToWorldMatrix;
                Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                for (int c = 0; c < 8; c++) {
                    Vector3 p = m.MultiplyPoint3x4(new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z));
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
                return $"x {min.x:0.00}..{max.x:0.00} y {min.y:0.00}..{max.y:0.00} z {min.z:0.00}..{max.z:0.00}";
            }
            string Point(Transform t) => t == null ? "none" : $"{Path(t)} at {toRoot.MultiplyPoint3x4(t.position):F2}";

            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true)) {
                Renderer renderer = filter.GetComponent<Renderer>();
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) {
                    continue;
                }
                string materials = renderer == null ? "no renderer" : string.Join("+", renderer.sharedMaterials.Where(m => m != null).Select(m => m.name));
                AutoTest.Log($"anatomy {label} mesh {Path(filter.transform)}: {mesh.name}, {mesh.vertexCount} vertices, {(mesh.isReadable ? "readable" : "not readable")}, "
                    + $"{(filter.gameObject.activeInHierarchy || root.gameObject.scene.name == null ? "" : "inactive, ")}{materials}, {Box(filter.transform, mesh.bounds)}");
            }
            foreach (Collider collider in root.GetComponentsInChildren<Collider>(true)) {
                Bounds b;
                switch (collider) {
                    case BoxCollider box: b = new Bounds(box.center, box.size); break;
                    case SphereCollider sphere: b = new Bounds(sphere.center, Vector3.one * sphere.radius * 2f); break;
                    case CapsuleCollider capsule: b = new Bounds(capsule.center, new Vector3(capsule.radius * 2f, capsule.height, capsule.radius * 2f)); break;
                    case MeshCollider mc when mc.sharedMesh != null: b = mc.sharedMesh.bounds; break;
                    default: continue;
                }
                AutoTest.Log($"anatomy {label} collider {Path(collider.transform)}: {collider.GetType().Name}{(collider.isTrigger ? " trigger" : "")}, "
                    + $"layer {LayerMask.LayerToName(collider.gameObject.layer)}, {Box(collider.transform, b)}");
            }
            foreach (Chair chair in root.GetComponentsInChildren<Chair>(true)) {
                AutoTest.Log($"anatomy {label} chair {Path(chair.transform)}: '{chair.m_name}', animation {chair.m_attachAnimation}, in ship {chair.m_inShip}, "
                    + $"use distance {chair.m_useDistance:0.0}, hover offset {chair.m_hoverOffset:0.00}, detach {chair.m_detachOffset:F2}, attach {Point(chair.m_attachPoint)}");
            }
            foreach (ShipControlls helm in root.GetComponentsInChildren<ShipControlls>(true)) {
                AutoTest.Log($"anatomy {label} helm {Path(helm.transform)}: '{helm.m_hoverText}', animation {helm.m_attachAnimation}, range {helm.m_maxUseRange:0.0}, "
                    + $"detach {helm.m_detachOffset:F2}, attach {Point(helm.m_attachPoint)}");
            }
            foreach (Ladder ladder in root.GetComponentsInChildren<Ladder>(true)) {
                AutoTest.Log($"anatomy {label} ladder {Path(ladder.transform)}: '{ladder.m_name}', use distance {ladder.m_useDistance:0.0}, target {Point(ladder.m_targetPos)}");
            }
            IEnumerable<string> behaviours = root.GetComponentsInChildren<MonoBehaviour>(true).Where(b => b != null && (b is Chair || b is ShipControlls || b is Ladder) == false)
                .Select(b => $"{Path(b.transform)}:{b.GetType().Name}");
            AutoTest.Log($"anatomy {label} components: {string.Join(", ", behaviours)}");
        }

        private static IEnumerator Photos(string label, Rigidbody body, Vector3 toward) {
            Transform t = body.transform;
            List<Vector3> points = new List<Vector3>();
            foreach (MeshFilter filter in t.GetComponentsInChildren<MeshFilter>()) {
                Renderer renderer = filter.GetComponent<Renderer>();
                if (renderer == null || filter.sharedMesh == null || StudySteps.Skipped(filter.transform, renderer)
                    || (renderer.sharedMaterial != null && renderer.sharedMaterial.name.ToLowerInvariant().Contains("watermask"))) {
                    continue;
                }
                Bounds b = filter.sharedMesh.bounds;
                Matrix4x4 m = t.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (int c = 0; c < 8; c++) {
                    points.Add(m.MultiplyPoint3x4(new Vector3((c & 1) == 0 ? b.min.x : b.max.x, (c & 2) == 0 ? b.min.y : b.max.y, (c & 4) == 0 ? b.min.z : b.max.z)));
                }
            }
            if (points.Count == 0) {
                yield break;
            }
            float zMin = points.Min(p => p.z), zMax = points.Max(p => p.z), length = zMax - zMin, mid = (zMin + zMax) * 0.5f;
            float half = points.Max(p => Mathf.Abs(p.x));
            float side = Vector3.Dot(t.right, toward) >= 0f ? 1f : -1f;
            System.Func<float, float> Deck = z => {
                float y = StudySteps.DeckAt(t, body, z, 20f);
                return float.IsNaN(y) ? 0.5f : y;
            };
            System.Func<float, float> Top = z => points.Where(p => Mathf.Abs(p.z - z) < length * 0.08f).Select(p => p.y).DefaultIfEmpty(2f).Max();
            // Our ship is drawn as a few meshes the whole ship long, so its bounds say nothing about its shape along it.
            ShipModel model = body.GetComponent<BakedShip>()?.Model;
            if (model != null) {
                float center = model.Center;
                zMin = model.SternTip - center;
                zMax = model.BowTip - center;
                length = zMax - zMin;
                mid = model.Mid - center;
                half = body.GetComponent<BakedShip>().Header.Beam * 0.5f;
                Top = z => TierSteps.TopAt(model, Mathf.Clamp(z + center, model.SternTip, model.BowTip));
                Deck = z => {
                    float y = TierSteps.FloorAt(model, z + center);
                    return float.IsNaN(y) ? model.FloorAt(Mathf.Clamp(z + center, model.KeelMin, model.KeelMax)) : y;
                };
                foreach (bool bow in new[] { true, false }) {
                    Ornaments.Post post = Ornaments.Of(model, bow);
                    float dir = bow ? 1f : -1f;
                    float tall = post.Top.y - post.Foot.y + 2f;
                    Vector3 look = new Vector3(0f, post.Foot.y + tall * 0.3f, post.Foot.z - center - dir * 1.5f);
                    yield return StudySteps.CameraShot(t.TransformPoint(side * (tall * 1.6f + 3f), look.y + 1f, look.z - dir * 3f), t.TransformPoint(look),
                        $"anatomy {label} {(bow ? "bow" : "stern")} carving");
                }
                float ledge = model.LedgeAt(model.Mid);
                if (ledge > 0f) {
                    float walk = model.Top(model.Mid) - ShipModel.LedgeBelowTop;
                    float across = side * -(model.LedgeFront(model.Mid) + model.LedgeWidth(model.Mid) * 0.5f);
                    yield return StudySteps.CameraShot(t.TransformPoint(across, walk + 1.6f, mid - length * 0.15f), t.TransformPoint(across - side * 6f, walk + 0.8f, mid + length * 0.2f), $"anatomy {label} walkway");
                }
            }
            Vector3 At(float x, float y, float z) => t.TransformPoint(x, y, z);

            float bowZ = zMax - length * 0.06f, sternZ = zMin + length * 0.06f;
            float bowTop = Top(bowZ), sternTop = Top(sternZ);
            float near = Mathf.Max(3f, length * 0.12f);
            yield return StudySteps.CameraShot(At(side * near, bowTop * 0.8f, zMax + near * 0.8f), At(0f, bowTop * 0.75f, zMax - length * 0.03f), $"anatomy {label} bow");
            yield return StudySteps.CameraShot(At(side * near, sternTop * 0.8f, zMin - near * 0.8f), At(0f, sternTop * 0.75f, zMin + length * 0.03f), $"anatomy {label} stern");
            float aft = mid - length * 0.3f, fore = mid + length * 0.3f;
            yield return StudySteps.CameraShot(At(0f, Deck(aft) + 1.7f, aft), At(0f, Deck(fore) + 0.6f, zMax - length * 0.05f), $"anatomy {label} inside forward");
            yield return StudySteps.CameraShot(At(0f, Deck(fore) + 1.7f, fore), At(0f, Deck(aft) + 0.6f, zMin + length * 0.05f), $"anatomy {label} inside aft");
            float top = Top(mid);
            yield return StudySteps.CameraShot(At(-side * half * 0.2f, top + 0.6f, mid - length * 0.2f), At(side * half * 0.8f, Deck(mid) + 0.5f, mid + length * 0.1f), $"anatomy {label} side inside");
            yield return StudySteps.CameraShot(At(side * (half + 1.2f), top + 0.3f, mid - length * 0.15f), At(side * half, top - 0.3f, mid + length * 0.15f), $"anatomy {label} trim");
            AutoTest.Log($"anatomy {label} photographed: length {length:0.0}, half-beam {half:0.00}, top amidships {top:0.00}, deck amidships {Deck(mid):0.00}, "
                + $"deck at 30% fore {Deck(fore):0.00}, 30% aft {Deck(aft):0.00}, deck near bow {Deck(bowZ):0.00}, near stern {Deck(sternZ):0.00}, bow top {bowTop:0.00}, stern top {sternTop:0.00}");
        }

        // The player takes the helm and looks ahead at the horizon, as a helmsman does, with the camera at its
        // starting distance and then as far out as it goes on a boat.
        private static IEnumerator HelmView(string label, Rigidbody body) {
            Player player = Player.m_localPlayer;
            ShipControlls helm = body.GetComponentInChildren<ShipControlls>();
            if (helm == null) {
                yield break;
            }
            if (player.InDebugFlyMode()) {
                AutoTest.RunCommand("fly");
            }
            Ship ship = body.GetComponent<Ship>();
            Vector3 stand = helm.m_attachPoint.position + Vector3.up * 0.5f + body.transform.forward * 0.3f;
            yield return StandOn(stand);
            helm.Interact(player, false, false);
            yield return new WaitForSeconds(1.5f);
            if (player.IsAttachedToShip() == false) {
                AutoTest.Log($"anatomy {label} helm: could not take it (standing on ship {player.GetStandingOnShip() == ship})");
                yield break;
            }
            Transform t = body.transform;
            AutoTest.Log($"anatomy {label} helm: seat at {t.InverseTransformPoint(helm.m_attachPoint.position):F2}, eye at {t.InverseTransformPoint(player.m_eye.position):F2}");
            GameCamera camera = GameCamera.instance;
            FieldInfo distance = typeof(GameCamera).GetField("m_distance", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (float d in new[] { 4f, camera.m_maxDistanceBoat }) {
                distance.SetValue(camera, d);
                player.SetMouseLookForward(true);
                yield return new WaitForSeconds(1.5f);
                player.SetMouseLookForward(true);
                yield return new WaitForSeconds(0.5f);
                AutoTest.Log($"anatomy {label} helm view at {d:0.0} m: camera at {t.InverseTransformPoint(camera.transform.position):F2}");
                AutoTest.Shot($"anatomy {label} helm {d:0} m");
            }
            player.AttachStop();
            yield return new WaitForSeconds(1f);
        }

        // Puts the player on the bow's hold-fast and photographs them hanging on from beside the bow.
        private static IEnumerator HoldFastView(string label, Rigidbody body, Vector3 toward) {
            Chair hold = body.GetComponentsInChildren<Chair>().FirstOrDefault(c => c.m_attachAnimation == "attach_dragon");
            if (hold == null) {
                yield break;
            }
            Player player = Player.m_localPlayer;
            if (player.InDebugFlyMode()) {
                AutoTest.RunCommand("fly");
            }
            yield return StandOn(hold.m_attachPoint.position + Vector3.up * 0.2f);
            hold.Interact(player, false, false);
            yield return new WaitForSeconds(1.5f);
            Transform t = body.transform;
            Vector3 at = hold.m_attachPoint.position;
            AutoTest.Log($"anatomy {label} hold-fast: {(player.IsAttached() ? "holding on" : "could not take hold")} at {t.InverseTransformPoint(at):F2}");
            float side = Vector3.Dot(t.right, toward) >= 0f ? 1f : -1f;
            yield return StudySteps.CameraShot(at + t.right * (side * 5f) + t.forward * 3f + Vector3.up * 1.5f, at + Vector3.up, $"anatomy {label} hold-fast");
            player.AttachStop();
            yield return new WaitForSeconds(1f);
        }

        private static string Format(object value) {
            switch (value) {
                case float f: return f.ToString("0.###", CultureInfo.InvariantCulture);
                case Vector3 v: return v.ToString("F2");
                default: return value.ToString();
            }
        }
    }
}
