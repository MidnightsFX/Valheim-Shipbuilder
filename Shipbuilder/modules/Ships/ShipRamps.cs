using HarmonyLib;
using Jotunn.Managers;
using Shipbuilder.modules.Geometry;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // A launched ship's docking ramps. Whoever simulates the ship finds how far down a ramp may come before it rests on
    // the dock, the shore or the water, and keeps that in the ship's network data, from which every machine swings its
    // own copy down. While a ramp is down the ship is moored: held level and still, so that carts and animals can cross.
    internal sealed class ShipRamps : MonoBehaviour {
        private const string LowerRpc = "SB_Ramp";
        private const string AnswerRpc = "SB_RampSays";
        private const string Moving = "$sb_msg_rampmoving", Blocked = "$sb_msg_rampblocked", Used = "$sb_msg_rampused";
        // To port and to starboard: how far the first leaf has swung out, then how far each next one bends down from
        // it, in degrees. Zero for a ramp that is up.
        private static readonly int[] Keys = { "sb_ramp_p".GetStableHashCode(), "sb_ramp_s".GetStableHashCode() };
        private const float Seconds = 3f;
        // Degrees above and below level a ramp may rest.
        private const float Highest = 30f, Steepest = 42f, MostBend = 45f;
        // A leaf's box starts this far from the hinge, clear of the hull and the dock's very edge.
        private const float FromHinge = 0.4f;
        private const float StillSpeed = 1.5f;

        internal sealed class Ramp {
            public RampSpot Spot;
            public int Key;
            public Transform[] Leaves;
            public Vector3 Rest;
            // 0 up, 1 all the way down.
            public float Open;
            public bool Lowered;
            public (Transform rope, Vector3 post, Vector3 leaf)[] Ropes;
        }

        private static int restMask;
        private static EffectList openEffect, closeEffect;

        private readonly List<Ramp> ramps = new List<Ramp>();
        private ZNetView nview;
        private Rigidbody body;
        private Ship ship;
        private BakedShip baked;
        private bool held;

        internal IReadOnlyList<Ramp> Ramps => ramps;

        // Read from the network data until the ship is built, so that one loaded with its ramp down never drifts off.
        internal bool Moored => ramps.Any(r => r.Open > 0.02f) || (nview != null && nview.IsValid() && Keys.Any(k => nview.GetZDO().GetVec3(k, Vector3.zero) != Vector3.zero));

        private void Awake() {
            Init();
            if (nview == null || nview.GetZDO() == null) {
                enabled = false;
                return;
            }
            nview.Register<int, bool>(LowerRpc, RPC_Lower);
            nview.Register<string>(AnswerRpc, RPC_Answer);
        }

        // A blueprint already cached builds the ship inside BakedShip.Awake, which runs before this one's.
        private void Init() {
            nview ??= GetComponent<ZNetView>();
            body ??= GetComponent<Rigidbody>();
            ship ??= GetComponent<Ship>();
            baked ??= GetComponent<BakedShip>();
            if (restMask == 0) {
                restMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain");
                Door gate = PrefabManager.Instance.GetPrefab("wood_gate")?.GetComponent<Door>();
                openEffect = gate != null ? gate.m_openEffects : new EffectList();
                closeEffect = gate != null ? gate.m_closeEffects : new EffectList();
            }
        }

        // `leaves` hang one from the next, each drawn and solid in its own joint's frame.
        internal void Add(RampSpot spot, Transform[] leaves, (Transform rope, Vector3 post, Vector3 leaf)[] ropes) {
            Init();
            Ramp ramp = new Ramp { Spot = spot, Leaves = leaves, Ropes = ropes, Key = Keys[spot.Side < 0f ? 0 : 1] };
            ramps.Add(ramp);
            ramp.Rest = nview.GetZDO().GetVec3(ramp.Key, Vector3.zero);
            ramp.Lowered = ramp.Rest != Vector3.zero;
            ramp.Open = ramp.Lowered ? 1f : 0f;
            Show(ramp);
        }

        private void Update() {
            if (nview.IsValid() == false) {
                return;
            }
            foreach (Ramp ramp in ramps) {
                Vector3 rest = nview.GetZDO().GetVec3(ramp.Key, Vector3.zero);
                bool lowered = rest != Vector3.zero;
                if (lowered != ramp.Lowered) {
                    ramp.Lowered = lowered;
                    (lowered ? openEffect : closeEffect).Create(transform.TransformPoint(ramp.Spot.Hinge), transform.rotation);
                }
                if (lowered) {
                    ramp.Rest = rest;
                }
                float open = Mathf.MoveTowards(ramp.Open, lowered ? 1f : 0f, Time.deltaTime / Seconds);
                if (open != ramp.Open) {
                    ramp.Open = open;
                    Show(ramp);
                }
            }
        }

        private void FixedUpdate() {
            if (nview.IsValid() == false || baked.Sliding) {
                return;
            }
            bool moored = Moored;
            if (moored == false || nview.IsOwner() == false) {
                if (held) {
                    body.isKinematic = false;
                    held = false;
                }
                return;
            }
            held = true;
            body.isKinematic = true;
            (Vector3 position, Quaternion rotation) = Mooring();
            body.MovePosition(Vector3.MoveTowards(body.position, position, 0.6f * Time.fixedDeltaTime));
            body.MoveRotation(Quaternion.RotateTowards(body.rotation, rotation, 10f * Time.fixedDeltaTime));
        }

        // Level, and as deep as the ship floats in still water.
        private (Vector3, Quaternion) Mooring() =>
            (new Vector3(body.position.x, ZoneSystem.instance.m_waterLevel - baked.Header.Draft, body.position.z), Quaternion.Euler(0f, body.rotation.eulerAngles.y, 0f));

        private static float Bend(Ramp ramp, int k) => k == 1 ? ramp.Rest.y : ramp.Rest.z;

        private static void Show(Ramp ramp) {
            for (int k = 0; k < ramp.Leaves.Length; k++) {
                float share = k == 0 ? Mathf.SmoothStep(0f, 1f, ramp.Open / 0.9f) : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f + 0.15f * (k - 1), 0.8f + 0.1f * (k - 1), ramp.Open));
                ramp.Leaves[k].localRotation = k == 0 ? ramp.Spot.Swing(ramp.Rest.x * share) : ramp.Spot.Unfold(k, (180f + (k % 2 == 1 ? 1f : -1f) * Bend(ramp, k)) * share);
            }
            foreach ((Transform rope, Vector3 post, Vector3 leaf) in ramp.Ropes) {
                rope.gameObject.SetActive(ramp.Open > 0.03f);
                Stretch(rope, post, rope.parent.InverseTransformPoint(ramp.Leaves[0].TransformPoint(leaf)));
            }
        }

        // Lays a rope a metre long between two points in its parent's frame.
        internal static void Stretch(Transform rope, Vector3 from, Vector3 to) {
            Vector3 along = to - from;
            rope.localPosition = from;
            rope.localScale = new Vector3(1f, 1f, Mathf.Max(0.001f, along.magnitude));
            if (along.sqrMagnitude > 1e-6f) {
                rope.localRotation = Quaternion.LookRotation(along);
            }
        }

        internal void Toggle(Ramp ramp) => nview.InvokeRPC(LowerRpc, ramp.Spot.Side < 0f ? 0 : 1, ramp.Lowered == false);

        private void RPC_Lower(long sender, int side, bool lower) {
            Ramp ramp = ramps.FirstOrDefault(r => r.Key == Keys[Mathf.Clamp(side, 0, 1)]);
            if (nview.IsOwner() == false || ramp == null) {
                return;
            }
            if (lower == false) {
                if (InUse(ramp)) {
                    nview.InvokeRPC(sender, AnswerRpc, Used);
                } else {
                    nview.GetZDO().Set(ramp.Key, Vector3.zero);
                }
                return;
            }
            if (baked.Sliding || ship.GetSpeedSetting() != Ship.Speed.Stop || (body.isKinematic == false && body.linearVelocity.magnitude > StillSpeed)) {
                nview.InvokeRPC(sender, AnswerRpc, Moving);
                return;
            }
            if (Lower(ramp.Spot) is Vector3 rest) {
                nview.GetZDO().Set(ramp.Key, rest);
            } else {
                nview.InvokeRPC(sender, AnswerRpc, Blocked);
            }
        }

        private void RPC_Answer(long sender, string says) {
            if (says == Moving || says == Blocked || says == Used) {
                Player.m_localPlayer?.Message(MessageHud.MessageType.Center, says);
            }
        }

        // Swings the ramp down in one piece until something stops it, then lets each leaf past the first down the same
        // way, so that on a dock higher than the deck the rest lies down on it. Null when there is no room to start.
        private Vector3? Lower(RampSpot spot) {
            (Vector3 at, Quaternion level) = Mooring();
            float water = ZoneSystem.instance.m_waterLevel;
            Vector3 rest = new Vector3(spot.Level - Highest, 0f, 0f);
            if (Hits(spot, rest, 0, at, level)) {
                return null;
            }
            Vector3 Tip(Vector3 pose) => at + level * End(spot, pose);
            for (float a = rest.x; a <= spot.Level + Steepest && Tip(rest).y > water - 0.3f; a += 0.5f) {
                Vector3 next = new Vector3(a, 0f, 0f);
                if (Hits(spot, next, 0, at, level)) {
                    break;
                }
                rest = next;
            }
            for (int k = 1; k < spot.Leaves; k++) {
                for (float b = 0.5f; b <= MostBend && Tip(rest).y > water - 0.3f; b += 0.5f) {
                    Vector3 next = rest;
                    next[k] = b;
                    if (Hits(spot, next, k, at, level)) {
                        break;
                    }
                    rest = next;
                }
            }
            return rest;
        }

        // Each leaf's turn and joint, in the ship's frame, with the ramp all the way down as `rest` has it.
        private static List<(Vector3 joint, Quaternion turn)> Pose(RampSpot spot, Vector3 rest) {
            List<(Vector3 joint, Quaternion turn)> pose = new List<(Vector3, Quaternion)> { (spot.Hinge, spot.Swing(rest.x)) };
            for (int k = 1; k < spot.Leaves; k++) {
                (Vector3 joint, Quaternion turn) = pose[k - 1];
                pose.Add((joint + turn * (spot.Joint(k) - spot.Joint(k - 1)), turn * spot.Unfold(k, 180f + (k % 2 == 1 ? 1f : -1f) * rest[k])));
            }
            return pose;
        }

        // The middle of a lowered ramp's outer end.
        internal static Vector3 End(RampSpot spot, Vector3 rest) {
            int k = spot.Leaves - 1;
            (Vector3 joint, Quaternion turn) = Pose(spot, rest)[k];
            return joint + turn * (spot.At(0f, k % 2 == 1 ? 0f : spot.Leaf, Geometry.Ramps.Depths(k).tread) - spot.Joint(k));
        }

        private static bool Hits(RampSpot spot, Vector3 rest, int from, Vector3 at, Quaternion level) {
            List<(Vector3 joint, Quaternion turn)> pose = Pose(spot, rest);
            for (int k = from; k < spot.Leaves; k++) {
                (float tread, float under) = Geometry.Ramps.Depths(k);
                float skip = k == 0 ? FromHinge : k == from ? 0.1f : 0f;
                // Past the first leaf, the joint is at the top of odd leaves and at the foot of even ones.
                float middle = spot.Leaf * 0.5f + (k % 2 == 1 ? -skip : skip) * 0.5f;
                Vector3 center = pose[k].joint + pose[k].turn * (spot.At(0f, middle, (tread + under) * 0.5f) - spot.Joint(k));
                Vector3 half = new Vector3(Geometry.Ramps.Thickness, spot.Leaf - skip, spot.Width - 0.1f) * 0.5f;
                if (Physics.CheckBox(at + level * center, half, level * pose[k].turn * Geometry.Ramps.LeafTurn(spot), restMask, QueryTriggerInteraction.Ignore)) {
                    return true;
                }
            }
            return false;
        }

        // Where a ramp's passengers step on from the dock and where they arrive on deck, in the ship's frame.
        internal static (Vector3 foot, Vector3 head) Path(Ramp ramp) {
            Vector3 outward = Outward(ramp);
            return (End(ramp.Spot, ramp.Rest) + outward * 1.2f, ramp.Spot.Hinge - outward * 1.5f);
        }

        private static Vector3 Outward(Ramp ramp) => Vector3.Cross(ramp.Spot.Along, Vector3.up) * -ramp.Spot.Side;

        // Whether anyone stands on the ramp, or a cart on it or partly across its hinge.
        private bool InUse(Ramp ramp) {
            Vector3 end = End(ramp.Spot, ramp.Rest) - ramp.Spot.Hinge;
            float reach = Vector3.Dot(end, Outward(ramp));
            bool On(Vector3 at, float inside) {
                Vector3 local = transform.InverseTransformPoint(at) - ramp.Spot.Hinge;
                float along = Vector3.Dot(local, Outward(ramp));
                return along > -inside && along < reach + 0.2f && Mathf.Abs(Vector3.Dot(local, ramp.Spot.Along)) < ramp.Spot.Width * 0.5f + 0.4f
                    && local.y > Mathf.Min(0f, end.y) - 0.5f && local.y < Mathf.Max(0f, end.y) + 2f;
            }
            return Character.GetAllCharacters().Any(c => On(c.transform.position, 0f)) || Vagon.m_instances.Any(v => On(v.transform.position, 1.2f));
        }

        // The Karve's helm asks for more or less speed through these.
        [HarmonyPatch]
        private static class SailPatch {
            [HarmonyPatch(typeof(Ship), nameof(Ship.Forward)), HarmonyPatch(typeof(Ship), nameof(Ship.Backward)), HarmonyPrefix]
            private static bool Prefix(Ship __instance) {
                if (__instance.TryGetComponent(out ShipRamps ramps) == false || ramps.Moored == false) {
                    return true;
                }
                Player.m_localPlayer?.Message(MessageHud.MessageType.Center, "$sb_msg_rampdown");
                return false;
            }
        }
    }

    // What a crew aims at to work a ramp: any of its leaves, up or down.
    internal sealed class RampControl : MonoBehaviour, Hoverable, Interactable {
        private ShipRamps owner;
        private ShipRamps.Ramp ramp;

        internal void Init(ShipRamps ramps, ShipRamps.Ramp on) {
            owner = ramps;
            ramp = on;
        }

        public string GetHoverName() => Localization.instance.Localize("$sb_piece_ramp");

        public string GetHoverText() => Localization.instance.Localize($"$sb_piece_ramp\n[<color=yellow><b>$KEY_Use</b></color>] {(ramp.Lowered ? "$sb_ramp_raise" : "$sb_ramp_lower")}"
            + (ramp.Lowered ? "\n[<color=yellow><b>$KEY_AltPlace + $KEY_Use</b></color>] $sb_ramp_call" : ""));

        public float GetHoverOffset() => 0f;

        public bool Interact(Humanoid user, bool hold, bool alt) {
            if (hold) {
                return false;
            }
            if (alt && ramp.Lowered) {
                int called = Boarding.Call(owner, ramp, user);
                user.Message(MessageHud.MessageType.Center, called > 0 ? $"$sb_msg_called {called}" : "$sb_msg_nonecalled");
            } else {
                owner.Toggle(ramp);
            }
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
