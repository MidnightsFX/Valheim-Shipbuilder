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

    // Not a test: with -Variables @{ VALHEIM_TEST_SB_CARVINGS = '1' } a run builds every tier's reference ship in
    // turn, photographs its masts and rigging with the sails set on the slipway, launches it and photographs its
    // bow and stern carvings from the side and from ahead or astern, to check how each sits on its post.
    internal static class CarvingSteps {
        internal static bool Enabled => AutoTest.SettingOn("SB_CARVINGS");

        internal static IEnumerator Run() {
            Player player = Player.m_localPlayer;
            const float room = 45f;
            Vector3 at = default, sea = default, center = default;
            List<Vector3> tried = new List<Vector3>();
            bool found = false;
            while (found == false && tried.Count < 10
                && FindShore(Vector3.zero, 20f, 64f, 5f, 3.5f, tried.Count > 0 ? tried[tried.Count - 1] : (Vector3?)null, out at, out sea)
                && tried.All(t => Vector3.Distance(t, at) > 80f)) {
                tried.Add(at);
                found = StudySteps.OpenWater(at, sea, new Vector3(sea.z, 0f, -sea.x), room * 0.5f, out center);
            }
            if (found == false) {
                AutoTest.Fail($"no shore with open water {room:0} m long off it");
                yield break;
            }
            Vector3 along = new Vector3(sea.z, 0f, -sea.x);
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
            foreach (Ship old in Object.FindObjectsByType<Ship>(FindObjectsSortMode.None).Where(b => Vector3.Distance(b.transform.position, center) < room)) {
                ZNetView nview = old.GetComponent<ZNetView>();
                if (nview != null && nview.IsValid()) {
                    nview.ClaimOwnership();
                    ZNetScene.instance.Destroy(old.gameObject);
                }
            }

            foreach (string key in TierRegistry.Keys) {
                string label = $"Shipbuilder {key}";
                List<Rigidbody> launched = new List<Rigidbody>();
                yield return StudySteps.BuildAndLaunch(great, key, label, launched, () => RigShots(great, label));
                if (launched.Count == 0) {
                    continue;
                }
                Rigidbody body = launched[0];
                StudySteps.Park(body, center, Quaternion.LookRotation(along));
                yield return Arrive(body.position - sea * 25f + Vector3.up * 6f, body.position);
                yield return new WaitForSeconds(6f);
                yield return Shots(label, body, -sea);
                ZNetView view = body.GetComponent<ZNetView>();
                view.ClaimOwnership();
                ZNetScene.instance.Destroy(body.gameObject);
                yield return new WaitForSeconds(1f);
            }
            EnvMan.instance.ResetDebugWind();
            AutoTest.RunCommand("resetenv");
        }

        // The whole ship from abeam and from ahead on the quarter, high enough to clear the standing stones by the
        // slipway, and the main masthead from ahead and its shroud feet close up.
        private static IEnumerator RigShots(Slipway great, string label) {
            ShipModel model = great.Current;
            PartRecord main = model.MainMast;
            if (main == null) {
                yield break;
            }
            MastSize size = Masts.Size(model, main);
            float length = model.BowTip - model.SternTip;
            float mid = model.Center;
            float high = size.Head;
            Vector3 At(float x, float y, float z) => great.transform.TransformPoint(x, great.KeelTop + y, z);
            float away = Mathf.Max(length, high * 1.4f) * 0.85f + 4f;
            yield return MoveTo(At(-away - 6f, 2f, mid - 8f), At(0f, 0f, mid), false);
            AutoTest.Log($"rig {label}: " + string.Join("; ", model.Of(PartRole.Mast).OrderBy(m => m.Z).Select(m => {
                MastSize s = Masts.Size(model, m);
                return $"{s.Role} at {m.Z:0.00}, {s.Height:0.0} m tall, sail {s.SailWidth:0.0} x {s.SailHeight:0.0} m";
            })));
            yield return StudySteps.CameraShot(At(-away, high * 0.5f, mid), At(0f, high * 0.45f, mid), $"rig {label} side");
            yield return StudySteps.CameraShot(At(-away * 0.55f, high * 0.8f + 4f, mid + away * 0.75f), At(0f, high * 0.4f, mid), $"rig {label} quarter");
            float near = size.Height * 0.16f + 1.5f;
            yield return StudySteps.CameraShot(At(-near, high * 0.9f, main.Z + near * 1.3f), At(0f, high * 0.94f, main.Z), $"rig {label} masthead");
            Vector2 side = model.Outline(main.Z - 0.8f).Last();
            yield return StudySteps.CameraShot(At(-side.x - 2.2f, side.y + 1.4f, main.Z + 1.2f), At(-side.x, side.y, main.Z - 1f), $"rig {label} shroud feet");
        }

        // From `toward`, a direction off the ship's side: each carving from abeam, then from outboard of its end.
        private static IEnumerator Shots(string label, Rigidbody body, Vector3 toward) {
            ShipModel model = body.GetComponent<BakedShip>()?.Model;
            if (model == null) {
                yield break;
            }
            Transform t = body.transform;
            float side = Vector3.Dot(t.right, toward) >= 0f ? 1f : -1f;
            foreach (bool bow in new[] { true, false }) {
                Ornaments.Post post = Ornaments.Of(model, bow);
                string end = bow ? "bow" : "stern";
                float dir = bow ? 1f : -1f;
                float tall = post.Height + post.Skirt;
                Vector3 look = new Vector3(0f, post.Foot.y + post.Height * 0.3f, post.Foot.z - model.Center);
                float away = tall * 1.8f + 1.5f;
                AutoTest.Log($"carving {label} {end}: {post.Height:0.00} m tall over a skirt {post.Skirt:0.00} m long, "
                    + $"neck {post.Width:0.00} x {post.Depth:0.00} m, widened {post.Widen:0.00}, stem {post.Stem:0.00} m, top {post.Top.y:0.00} m up");
                yield return StudySteps.CameraShot(t.TransformPoint(look + new Vector3(side * away, tall * 0.15f, 0f)), t.TransformPoint(look), $"carving {label} {end} side");
                yield return StudySteps.CameraShot(t.TransformPoint(look + new Vector3(side * away * 0.6f, tall * 0.35f, dir * away * 0.8f)), t.TransformPoint(look),
                    $"carving {label} {end} outboard");
                // The whole end, so the stem shows from the keel to the carving.
                float keelEnd = bow ? model.KeelMax : model.KeelMin;
                Vector3 whole = new Vector3(0f, post.Top.y * 0.45f, (post.Foot.z + keelEnd) * 0.5f - model.Center);
                float reach = Mathf.Max(post.Top.y, Mathf.Abs(post.Foot.z - keelEnd)) * 1.1f + 1.5f;
                yield return StudySteps.CameraShot(t.TransformPoint(whole + new Vector3(side * reach, 0.3f, dir * reach * 0.35f)), t.TransformPoint(whole),
                    $"carving {label} {end} whole");
            }
        }
    }
}
