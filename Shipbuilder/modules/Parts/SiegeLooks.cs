using Jotunn.Managers;
using Shipbuilder.modules.Geometry;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Parts {

    // A turret's ballista: its neck turns with `Yaw`, its bow tilts with `Pitch`, and it shoots from `Eye`. Its bow
    // is drawn back while `Armed` shows, and the missile on it is one of `Bolts`, by the missile's item name.
    internal sealed class BallistaRig {
        public Transform Root;
        public Transform Yaw;
        public Transform Pitch;
        public Transform Eye;
        public GameObject Armed;
        public GameObject Unarmed;
        public readonly Dictionary<string, GameObject> Bolts = new Dictionary<string, GameObject>();

        internal void Aim(float yaw, float pitch) {
            Yaw.localRotation = Quaternion.Euler(0f, yaw, 0f);
            Pitch.localRotation = Quaternion.Euler(-pitch, 0f, 0f);
        }
    }

    // A catapult turns with `Yaw` and throws with `Arm`, from `Load` where its load sits; the shot leaves from `Shoot`
    // along `Force`, given in the frame's own space, at the speed of the game's catapult.
    internal sealed class CatapultRig {
        public Transform Root;
        public Transform Yaw;
        public Transform Frame;
        public Vector3 Force = Vector3.forward;
        public Transform Arm;
        public Transform Load;
        // Where somebody in the bucket sits, facing the way it throws.
        public Transform Seat;
        public Transform Shoot;
        public Vector3 ArmRest;
    }

    // The game's own ballista and catapult, copied as plain meshes: their pieces carry network objects, wheels and
    // legs a ship has no use for. A ship piece shows them where its geometry says (TurretSpot, CatapultSpot).
    internal static class SiegeLooks {
        internal const string RootName = "sb_siege";
        internal const string BallistaPrefab = "piece_turret";
        internal const string CatapultPrefab = "Catapult";

        internal static Turret Ballista => Prefab(BallistaPrefab)?.GetComponent<Turret>();
        internal static Catapult Catapult => Prefab(CatapultPrefab)?.GetComponentInChildren<Catapult>(true);

        private static GameObject Prefab(string name) => PrefabManager.Instance.GetPrefab(name);

        internal static BallistaRig ShowBallista(Transform parent, TurretSpot spot, int layer) {
            BallistaRig rig = new BallistaRig { Root = NewChild(parent, RootName, layer) };
            rig.Yaw = NewChild(rig.Root, "yaw", layer);
            rig.Pitch = NewChild(rig.Yaw, "pitch", layer);
            Place(rig.Root, spot);
            Turret turret = Ballista;
            if (turret == null) {
                Logger.LogWarning($"No {BallistaPrefab} to show a turret's ballista with.");
                rig.Eye = rig.Pitch;
                return rig;
            }
            Transform pivot = turret.m_turretBody.transform;
            Dictionary<string, GameObject> copied = new Dictionary<string, GameObject>();
            Copy(turret.m_turretNeck.transform, pivot, rig.Yaw, layer, copied);
            Copy(pivot, pivot, rig.Pitch, layer, copied);
            rig.Eye = NewChild(rig.Pitch, "eye", layer);
            Matrix4x4 eye = pivot.worldToLocalMatrix * turret.m_eye.transform.localToWorldMatrix;
            rig.Eye.localPosition = eye.GetColumn(3);
            rig.Eye.localRotation = eye.rotation;
            copied.TryGetValue(turret.m_turretBodyArmed.name, out rig.Armed);
            copied.TryGetValue(turret.m_turretBodyUnarmed.name, out rig.Unarmed);
            rig.Armed?.SetActive(true);
            rig.Unarmed?.SetActive(false);
            foreach (Turret.AmmoType ammo in turret.m_allowedAmmo.Where(a => a.m_ammo != null && a.m_visual != null)) {
                if (copied.TryGetValue(ammo.m_visual.name, out GameObject bolt)) {
                    bolt.SetActive(false);
                    rig.Bolts[ammo.m_ammo.name] = bolt;
                }
            }
            return rig;
        }

        internal static CatapultRig ShowCatapult(Transform parent, CatapultSpot spot, int layer) {
            CatapultRig rig = new CatapultRig { Root = NewChild(parent, RootName, layer) };
            rig.Yaw = NewChild(rig.Root, "yaw", layer);
            Place(rig.Root, spot);
            Catapult catapult = Catapult;
            if (catapult == null) {
                Logger.LogWarning($"No {CatapultPrefab} to show a catapult with.");
                rig.Frame = rig.Arm = rig.Load = rig.Seat = rig.Shoot = NewChild(rig.Yaw, "arm", layer);
                return rig;
            }
            Transform root = catapult.transform;
            MeshRenderer frame = root.GetComponentsInChildren<MeshRenderer>(true)
                .FirstOrDefault(r => r.transform.parent != null && r.transform.parent.name == "new" && r.GetComponent<MeshFilter>()?.sharedMesh != null);
            // The frame rode on its wheels; here its foot stands on the turntable.
            float bottom = frame == null ? 0.8f : Bottom(root, frame);
            Transform shifted = NewChild(rig.Yaw, "frame", layer);
            shifted.localPosition = Vector3.down * bottom;
            rig.Frame = shifted;
            rig.Force = root.InverseTransformPoint(catapult.m_forceVector.transform.position);
            if (frame != null) {
                CopyOne(frame, root, shifted, layer);
            }
            Transform arm = catapult.m_arm.transform;
            rig.Arm = NewChild(shifted, "arm", layer);
            Matrix4x4 at = root.worldToLocalMatrix * arm.localToWorldMatrix;
            rig.Arm.localPosition = at.GetColumn(3);
            rig.Arm.localRotation = at.rotation;
            rig.ArmRest = rig.Arm.localEulerAngles;
            if (arm.GetComponent<MeshFilter>()?.sharedMesh is Mesh mesh) {
                rig.Arm.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                rig.Arm.gameObject.AddComponent<MeshRenderer>().sharedMaterials = arm.GetComponent<MeshRenderer>().sharedMaterials.Select(m => ShipMaterials.Moving(m)).ToArray();
            }
            rig.Load = Point(rig.Arm, arm, catapult.m_loadPoint.transform, "load", layer);
            rig.Shoot = Point(rig.Arm, arm, catapult.m_shootPoint, "shoot", layer);
            rig.Seat = NewChild(rig.Arm, "seat", layer);
            rig.Seat.localPosition = rig.Load.localPosition;
            rig.Seat.rotation = shifted.rotation * Quaternion.LookRotation(new Vector3(rig.Force.x, 0f, rig.Force.z));
            return rig;
        }

        internal static void Place(Transform root, TurretSpot spot) {
            root.localPosition = spot.Pivot;
            root.localRotation = Quaternion.LookRotation(new Vector3(spot.Side, 0f, 0f), Vector3.up);
            root.localScale = Vector3.one * spot.Scale;
        }

        internal static void Place(Transform root, CatapultSpot spot) {
            root.localPosition = spot.Base;
            root.localRotation = Quaternion.identity;
            root.localScale = Vector3.one * spot.Scale;
        }

        private static Transform NewChild(Transform parent, string name, int layer) {
            Transform t = new GameObject(name) { layer = layer }.transform;
            t.SetParent(parent, false);
            return t;
        }

        private static Transform Point(Transform into, Transform from, Transform point, string name, int layer) {
            Transform t = NewChild(into, name, layer);
            Matrix4x4 at = from.worldToLocalMatrix * point.localToWorldMatrix;
            t.localPosition = at.GetColumn(3);
            t.localRotation = at.rotation;
            return t;
        }

        // Every mesh under `source`, placed in `into` as it stands from `frame`. A piece's inactive meshes are kept
        // only where the game turns them on itself: the ballista's loosed bow and its missiles.
        private static void Copy(Transform source, Transform frame, Transform into, int layer, Dictionary<string, GameObject> copied) {
            foreach (MeshRenderer renderer in source.GetComponentsInChildren<MeshRenderer>(true)) {
                if (renderer.gameObject.activeSelf == false && renderer.name != Ballista?.m_turretBodyUnarmed.name) {
                    continue;
                }
                GameObject go = CopyOne(renderer, frame, into, layer);
                if (go != null) {
                    copied[renderer.name] = go;
                }
            }
        }

        private static GameObject CopyOne(MeshRenderer renderer, Transform frame, Transform into, int layer) {
            Mesh mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null) {
                return null;
            }
            Matrix4x4 at = frame.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            GameObject go = new GameObject(renderer.name) { layer = layer };
            go.transform.SetParent(into, false);
            go.transform.localPosition = at.GetColumn(3);
            go.transform.localRotation = at.rotation;
            go.transform.localScale = at.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials.Select(m => ShipMaterials.Moving(m)).ToArray();
            return go;
        }

        private static float Bottom(Transform root, MeshRenderer renderer) {
            Bounds b = renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
            Matrix4x4 at = root.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            float bottom = float.MaxValue;
            for (int i = 0; i < 8; i++) {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                bottom = Mathf.Min(bottom, at.MultiplyPoint3x4(corner).y);
            }
            return bottom;
        }
    }
}
