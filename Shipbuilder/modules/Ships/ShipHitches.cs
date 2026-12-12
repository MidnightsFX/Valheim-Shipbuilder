using HarmonyLib;
using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // A launched ship's hitching posts. What is tied to one keeps, in its own network data, the ship's lasting number
    // and where aboard it stands; a ship's network id will not do, as the game hands out new ones each time a world
    // loads.
    internal sealed class ShipHitches : MonoBehaviour {
        internal const float Reach = 6f;
        internal const int PerPost = 4;
        private const float LookEvery = 0.5f;
        private const string TieRpc = "SB_Tie", UntieRpc = "SB_Untie";
        private static readonly int NumberKey = "sb_number".GetStableHashCode();

        private readonly List<Vector3> posts = new List<Vector3>();
        private ZNetView nview;
        private float nextLook;

        internal IReadOnlyList<Vector3> Posts => posts;

        internal long Number => nview != null && nview.IsValid() ? nview.GetZDO().GetLong(NumberKey) : 0L;

        private void Awake() {
            nview ??= GetComponent<ZNetView>();
            if (nview == null || nview.GetZDO() == null) {
                enabled = false;
                return;
            }
            nview.Register<ZDOID, int>(TieRpc, RPC_Tie);
            nview.Register<int>(UntieRpc, RPC_Untie);
        }

        internal int Add(Vector3 head) {
            nview ??= GetComponent<ZNetView>();
            posts.Add(head);
            return posts.Count - 1;
        }

        // Finds what another player has tied to this ship.
        private void Update() {
            if (posts.Count == 0 || Time.time < nextLook || nview.IsValid() == false) {
                return;
            }
            nextLook = Time.time + LookEvery;
            long number = Number;
            if (number == 0L) {
                if (nview.IsOwner()) {
                    nview.GetZDO().Set(NumberKey, ((long)Random.Range(1, int.MaxValue) << 32) | (uint)Random.Range(int.MinValue, int.MaxValue));
                }
                return;
            }
            foreach (Character character in Character.GetAllCharacters()) {
                Hitched.Resume(character);
            }
            foreach (Vagon cart in Vagon.m_instances) {
                Hitched.Resume(cart);
            }
        }

        // Whoever simulates an animal or cart ties and unties it. Another player's claim and change would be dropped
        // wherever its owner had meanwhile written to it more often, as happens all the time on a moving ship.
        internal void Tie(Component thing, int post) => nview.InvokeRPC(ZNetView.Everybody, TieRpc, thing.GetComponent<ZNetView>().GetZDO().m_uid, post);

        internal void Untie(int post) => nview.InvokeRPC(ZNetView.Everybody, UntieRpc, post);

        private void RPC_Tie(long sender, ZDOID id, int post) {
            GameObject thing = ZNetScene.instance.FindInstance(id);
            if (thing == null || thing.GetComponent<ZNetView>().IsOwner() == false || post < 0 || post >= posts.Count || Number == 0L || On(post).Count() >= PerPost) {
                return;
            }
            if (thing.TryGetComponent(out Character animal) && animal.IsTamed()) {
                Hitched.Tie(animal, this, post);
            } else if (thing.TryGetComponent(out Vagon cart) && cart.InUse() == false) {
                Hitched.Tie(cart, this, post);
            }
        }

        private void RPC_Untie(long sender, int post) {
            foreach (Hitched tied in On(post).ToList()) {
                tied.Untie();
            }
        }

        internal IEnumerable<Hitched> On(int post) => Hitched.All.Where(h => h.Ship == this && h.Post == post);

        // The nearest tame animal or cart aboard and within reach of the post, or null.
        internal Component Nearest(int post) {
            Vector3 at = transform.TransformPoint(posts[post]);
            BakedShip ship = GetComponent<BakedShip>();
            return Character.GetAllCharacters().Where(c => c.IsTamed() && c.IsPlayer() == false && c.IsDead() == false).Cast<Component>()
                .Concat(Vagon.m_instances.Where(v => v.InUse() == false))
                .Where(c => Hitched.Holds(c) == false && Vector3.Distance(c.transform.position, at) < Reach && Boarding.Aboard(ship, c.transform.position))
                .OrderBy(c => Vector3.Distance(c.transform.position, at)).FirstOrDefault();
        }
    }

    // On an animal or cart tied to a hitching post: holds it where it stood on the deck, on every machine, however the
    // ship moves.
    internal sealed class Hitched : MonoBehaviour {
        internal static readonly HashSet<Hitched> All = new HashSet<Hitched>();
        private static readonly HashSet<GameObject> held = new HashSet<GameObject>();
        private static readonly int ShipKey = "sb_hitch".GetStableHashCode();
        private static readonly int PostKey = "sb_hitch_post".GetStableHashCode();
        private static readonly int AtKey = "sb_hitch_at".GetStableHashCode();
        private static readonly int TurnKey = "sb_hitch_turn".GetStableHashCode();
        // How long it waits for a ship that is not there, as while the world around it loads, before it is let go.
        private const float Patience = 20f;

        internal ShipHitches Ship;
        internal int Post;

        private ZNetView nview;
        private Character character;
        private Rigidbody[] bodies;
        private RigidbodyConstraints[] free;
        private LayerMask[] excluded;
        private Transform rope;
        private float alone;

        internal static bool Holds(Component thing) => held.Count > 0 && thing != null && held.Contains(thing.gameObject);

        internal static void Tie(Component thing, ShipHitches ship, int post) {
            ZDO zdo = thing.GetComponent<ZNetView>().GetZDO();
            Transform deck = ship.transform;
            Quaternion turn = Quaternion.Inverse(deck.rotation) * thing.transform.rotation;
            zdo.Set(AtKey, deck.InverseTransformPoint(thing.transform.position));
            // An animal stands upright on the deck; a cart keeps its tilt.
            zdo.Set(TurnKey, thing is Character ? Quaternion.Euler(0f, turn.eulerAngles.y, 0f) : turn);
            zdo.Set(PostKey, post);
            zdo.Set(ShipKey, ship.Number);
            Resume(thing);
        }

        internal void Untie() {
            if (nview.IsValid() && nview.IsOwner()) {
                nview.GetZDO().Set(ShipKey, 0L);
                Release();
            }
        }

        internal static void Resume(Component thing) {
            if (Holds(thing) || thing.TryGetComponent(out ZNetView view) == false || view.IsValid() == false || view.GetZDO().GetLong(ShipKey) == 0L) {
                return;
            }
            thing.gameObject.AddComponent<Hitched>();
        }

        private void Awake() {
            nview = GetComponent<ZNetView>();
            character = GetComponent<Character>();
            bodies = GetComponentsInChildren<Rigidbody>();
            free = bodies.Select(b => b.constraints).ToArray();
            excluded = bodies.Select(b => b.excludeLayers).ToArray();
            // Frozen rather than kinematic, since the game goes on giving the bodies speeds; and passing through the
            // ship, which it would otherwise push about.
            foreach (Rigidbody body in bodies) {
                body.constraints = RigidbodyConstraints.FreezeAll;
                body.excludeLayers = LayerMask.GetMask("vehicle");
            }
            if (character != null && nview.IsOwner()) {
                character.SetMoveDir(Vector3.zero);
                character.m_zanim.SetFloat(Character.s_forwardSpeed, 0f);
                character.m_zanim.SetFloat(Character.s_sidewaySpeed, 0f);
                character.m_zanim.SetFloat(Character.s_turnSpeed, 0f);
                character.m_zanim.SetBool(Character.s_onGround, true);
            }
            All.Add(this);
            held.Add(gameObject);
        }

        private void OnDestroy() {
            All.Remove(this);
            held.Remove(gameObject);
            if (rope != null) {
                Destroy(rope.gameObject);
            }
        }

        private void Release() {
            for (int i = 0; i < bodies.Length; i++) {
                if (bodies[i] != null) {
                    bodies[i].constraints = free[i];
                    bodies[i].excludeLayers = excluded[i];
                    bodies[i].linearVelocity = Vector3.zero;
                    bodies[i].angularVelocity = Vector3.zero;
                }
            }
            if (character != null) {
                character.m_maxAirAltitude = transform.position.y;
            }
            All.Remove(this);
            held.Remove(gameObject);
            Destroy(this);
        }

        private void FixedUpdate() => Hold();

        private void LateUpdate() {
            Hold();
            alone = Ship == null ? alone + Time.deltaTime : 0f;
            if (alone > Patience) {
                Untie();
            }
            if (Ship == null || Post >= Ship.Posts.Count) {
                return;
            }
            if (rope == null) {
                rope = ShipHitchRope.Make(Ship.transform);
            }
            Vector3 neck = character != null ? character.GetCenterPoint() + transform.forward * character.GetRadius() * 0.8f : GetComponent<Vagon>().m_attachPoint.position;
            ShipRamps.Stretch(rope, Ship.Posts[Post], Ship.transform.InverseTransformPoint(neck));
        }

        private void Hold() {
            if (nview.IsValid() == false) {
                return;
            }
            ZDO zdo = nview.GetZDO();
            long number = zdo.GetLong(ShipKey);
            if (number == 0L) {
                Release();
                return;
            }
            if (Ship == null || Ship.Number != number) {
                Ship = BakedShip.Instances.Select(b => b.GetComponent<ShipHitches>()).FirstOrDefault(s => s != null && s.Number == number);
            }
            if (Ship == null) {
                return;
            }
            Post = zdo.GetInt(PostKey);
            Transform deck = Ship.transform;
            transform.SetPositionAndRotation(deck.TransformPoint(zdo.GetVec3(AtKey, Vector3.zero)), deck.rotation * zdo.GetQuaternion(TurnKey, Quaternion.identity));
        }

        [HarmonyPatch]
        private static class Patches {
            [HarmonyPatch(typeof(Character), nameof(Character.Awake)), HarmonyPostfix]
            private static void Loaded(Character __instance) => Resume(__instance);

            [HarmonyPatch(typeof(Vagon), nameof(Vagon.Awake)), HarmonyPostfix]
            private static void Loaded(Vagon __instance) => Resume(__instance);

            [HarmonyPatch(typeof(Character), nameof(Character.UpdateMotion)), HarmonyPrefix]
            private static bool Still(Character __instance) => Holds(__instance) == false;

            // Another machine's copy would otherwise be moved to where its owner last had it.
            [HarmonyPatch(typeof(ZSyncTransform), nameof(ZSyncTransform.ClientSync)), HarmonyPrefix]
            private static bool Placed(ZSyncTransform __instance) => Holds(__instance) == false;

            [HarmonyPatch(typeof(Vagon), nameof(Vagon.Interact)), HarmonyPrefix]
            private static bool Tied(Vagon __instance, Humanoid character, bool hold) {
                if (Holds(__instance) == false) {
                    return true;
                }
                if (hold == false) {
                    character.Message(MessageHud.MessageType.Center, "$sb_msg_hitched");
                }
                return false;
            }
        }
    }

    internal static class ShipHitchRope {
        private static Mesh mesh;

        // A metre of rope along z, to be stretched between two points.
        internal static Transform Make(Transform parent) {
            if (mesh == null) {
                MeshData unit = new MeshData();
                unit.Rod(Vector3.zero, Vector3.forward, 0.018f, 5);
                mesh = unit.ToMesh("sb_rope");
            }
            GameObject go = new GameObject("sb_rope", typeof(MeshFilter), typeof(MeshRenderer)) { layer = parent.gameObject.layer };
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            go.GetComponent<MeshRenderer>().sharedMaterial = ShipMaterials.Get(MatKind.Rope, Color.white, 0);
            return go.transform;
        }
    }

    internal sealed class HitchPost : MonoBehaviour, Hoverable, Interactable {
        internal ShipHitches Owner;
        internal int Index;

        public string GetHoverName() => Localization.instance.Localize("$sb_piece_hitch");

        public string GetHoverText() {
            int tied = Owner.On(Index).Count();
            return Localization.instance.Localize($"$sb_piece_hitch ({tied} / {ShipHitches.PerPost})"
                + (tied < ShipHitches.PerPost ? "\n[<color=yellow><b>$KEY_Use</b></color>] $sb_hitch_tie" : "")
                + (tied > 0 ? "\n[<color=yellow><b>$KEY_AltPlace + $KEY_Use</b></color>] $sb_hitch_untie" : ""));
        }

        public float GetHoverOffset() => 0f;

        public bool Interact(Humanoid user, bool hold, bool alt) {
            if (hold || Owner.Number == 0L) {
                return false;
            }
            int tied = Owner.On(Index).Count();
            if (alt) {
                Owner.Untie(Index);
                return tied > 0;
            }
            if (tied >= ShipHitches.PerPost) {
                return false;
            }
            Component next = Owner.Nearest(Index);
            if (next == null) {
                user.Message(MessageHud.MessageType.Center, "$sb_msg_nohitch");
                return false;
            }
            Owner.Tie(next, Index);
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
    }
}
