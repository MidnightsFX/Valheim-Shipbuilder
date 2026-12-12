using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // A launched ship's turrets and catapult. Whoever simulates the ship picks each turret's target, aims and shoots
    // from the hold; the others aim their copies at the same target from the ship's network data. A crew turns,
    // loads and lets loose the catapult through requests to that same machine, which throws the load as the game's
    // catapult does. A player in its bucket is thrown by their own machine, which is the one that moves them.
    internal sealed class ShipGuns : MonoBehaviour {
        private const string AimRpc = "SB_CatAim";
        private const string LoadRpc = "SB_CatLoad";
        private const string RefundRpc = "SB_CatRefund";
        private const string FireRpc = "SB_CatFire";
        private static readonly int YawKey = "sb_cat_yaw".GetStableHashCode();
        private static readonly int LoadKey = "sb_cat_load".GetStableHashCode();
        private static readonly int CatShotKey = "sb_cat_shot".GetStableHashCode();
        // The game's ballista: seconds between shots, and how soon after one its bow is drawn back again.
        private const float Cooldown = 2f;
        private const float Rearm = 1f;
        private const float TurnRate = 70f;
        private const float ScanEvery = 0.5f;
        private const float AimTolerance = 2f;
        private const float NoVelocitySpeed = 60f;
        private const float CatapultTurnRate = 40f;
        // How far off a rider looks before the catapult is asked to follow, and how close to its seat counts as in it.
        private const float FollowBeyond = 2f;
        private const float InBucket = 1f;

        // Ballista missiles first, then crossbow bolts, then arrows.
        internal static readonly string[] AmmoKinds = { "$ammo_turretbolt", "$ammo_bolts", "$ammo_arrows" };
        private static readonly string[] FreeMissiles = { "TurretBoltWood", "TurretBoltWood", "TurretBoltWood", "TurretBoltWood", "TurretBolt", "TurretBolt", "TurretBoltFlametal", "TurretBoltBloodgold" };

        private static int solidMask;

        private ZNetView nview;
        private Rigidbody body;
        private Container hold;
        private readonly List<Gun> guns = new List<Gun>();
        private Sling sling;

        internal IReadOnlyList<Gun> Guns => guns;
        internal Sling Catapult => sling;

        internal sealed class Gun {
            public int Index;
            public TurretSpot Spot;
            public BallistaRig Rig;
            public float Yaw;
            public float Pitch;
            public Character Target;
            public ZDOID TargetId;
            public float NextScan;
            public KeyValuePair<int, int> TargetKey;
            public int ShotKey;
            public int Shots;
        }

        internal sealed class Sling {
            public CatapultSpot Spot;
            public CatapultRig Rig;
            public Player Rider;
            public float Boarded;
            public float Yaw;
            public string Shown;
            public GameObject Visual;
            public long Released;
            public int Throws;
        }

        private void Awake() {
            Init();
            if (nview == null || nview.GetZDO() == null) {
                enabled = false;
                return;
            }
            nview.Register<float>(AimRpc, RPC_Aim);
            nview.Register<string>(LoadRpc, RPC_Load);
            nview.Register<string>(RefundRpc, RPC_Refund);
            nview.Register(FireRpc, RPC_Fire);
            if (solidMask == 0) {
                solidMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle", "character", "character_net", "character_ghost", "character_noenv");
            }
        }

        private Container Hold => hold != null ? hold : (hold = transform.Find(ShipPrefab.HoldPath)?.GetComponent<Container>());

        // A blueprint already cached builds the ship inside BakedShip.Awake, which runs before this one's.
        private void Init() {
            nview ??= GetComponent<ZNetView>();
            body ??= GetComponent<Rigidbody>();
        }

        internal void AddTurret(Transform parent, TurretSpot spot, Transform colliders) {
            Init();
            int index = guns.Count;
            Gun gun = new Gun {
                Index = index, Spot = spot, Rig = SiegeLooks.ShowBallista(parent, spot, parent.gameObject.layer),
                TargetKey = ZDO.GetHashZDOID($"sb_gun{index}"), ShotKey = $"sb_gun{index}_shot".GetStableHashCode(),
            };
            guns.Add(gun);
            GameObject hover = new GameObject("sb_turret") { layer = colliders.gameObject.layer };
            hover.transform.SetParent(colliders, false);
            hover.transform.localPosition = spot.Pivot;
            hover.AddComponent<BoxCollider>().size = new Vector3(1.6f, 0.9f, 1.6f) * spot.Scale;
            hover.AddComponent<GunControl>().Init(this, gun, null);
        }

        internal void AddCatapult(Transform parent, CatapultSpot spot, Transform colliders) {
            Init();
            sling = new Sling { Spot = spot, Rig = SiegeLooks.ShowCatapult(parent, spot, parent.gameObject.layer) };
            sling.Yaw = nview.GetZDO().GetFloat(YawKey);
            int layer = colliders.gameObject.layer;
            GameObject table = new GameObject("sb_catapult_table") { layer = layer };
            table.transform.SetParent(colliders, false);
            table.transform.localPosition = spot.Base - Vector3.up * 0.11f;
            table.AddComponent<BoxCollider>().size = new Vector3(3.2f, 0.22f, 3.2f) * spot.Scale;
            table.AddComponent<GunControl>().Init(this, null, sling);
            // The frame turns with the catapult, so its box rides on the turning part of the copy.
            GameObject frame = new GameObject("sb_catapult_frame") { layer = layer };
            frame.transform.SetParent(sling.Rig.Yaw, false);
            frame.transform.localPosition = new Vector3(0f, 1.3f, 0.3f);
            frame.AddComponent<BoxCollider>().size = new Vector3(3.2f, 2.4f, 4.3f);
            frame.AddComponent<GunControl>().Init(this, null, sling, fire: true);
        }

        private void Update() {
            if (guns.Count == 0 && sling == null) {
                return;
            }
            bool owner = nview.IsOwner();
            double now = ZNet.instance.GetTimeSeconds();
            foreach (Gun gun in guns) {
                UpdateGun(gun, owner, now);
            }
            if (sling != null) {
                UpdateSling(owner);
            }
        }

        // Whom the game counts as an enemy of the crew: no player, tame or creature of the players' side, no animal,
        // and a dvergr only once angered.
        internal static bool Hostile(Character c) {
            if (c == null || c.IsDead() || c.IsPlayer() || c.IsTamed() || c.m_nview == null || c.m_nview.IsValid() == false) {
                return false;
            }
            BaseAI ai = c.GetBaseAI();
            // Deer, hares and the like are AnimalAI whatever faction they carry, and only ever flee.
            if (ai is AnimalAI) {
                return false;
            }
            switch (c.GetFaction()) {
                case Character.Faction.Players:
                case Character.Faction.AnimalsVeg:
                case Character.Faction.PlayerSpawned:
                case Character.Faction.TrainingDummy:
                    return false;
            }
            return ai == null || ai.IsAggravatable() == false || ai.IsAggravated();
        }

        // The yaw and pitch a turret turns to for `point`, from straight outboard and level.
        internal static (float yaw, float pitch) Angles(BallistaRig rig, Vector3 point) {
            Vector3 local = rig.Root.InverseTransformPoint(point);
            float yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg;
            return (yaw, pitch);
        }

        internal static bool InArc(float yaw, float pitch) =>
            Mathf.Abs(yaw) <= Turrets.YawLimit && pitch >= -Turrets.PitchDown && pitch <= Turrets.PitchUp;

        private void UpdateGun(Gun gun, bool owner, double now) {
            ZDO zdo = nview.GetZDO();
            if (owner) {
                if (Time.time >= gun.NextScan) {
                    gun.NextScan = Time.time + ScanEvery;
                    gun.Target = FindTarget(gun);
                    ZDOID id = gun.Target != null ? gun.Target.GetZDOID() : ZDOID.None;
                    if (zdo.GetZDOID(gun.TargetKey) != id) {
                        zdo.Set(gun.TargetKey, id);
                    }
                    gun.TargetId = id;
                }
            } else {
                ZDOID id = zdo.GetZDOID(gun.TargetKey);
                if (id != gun.TargetId || (gun.Target == null && id.IsNone() == false && Time.time >= gun.NextScan)) {
                    gun.NextScan = Time.time + ScanEvery;
                    gun.TargetId = id;
                    gun.Target = id.IsNone() ? null : ZNetScene.instance.FindInstance(id)?.GetComponent<Character>();
                }
            }
            float wantYaw = 0f;
            float wantPitch = 0f;
            bool aimed = false;
            ItemDrop.ItemData ammo = NextAmmo(gun.Spot.Level);
            if (gun.Target != null && gun.Target.IsDead() == false) {
                (wantYaw, wantPitch) = Angles(gun.Rig, AimPoint(gun, gun.Target, ammo));
                aimed = InArc(wantYaw, wantPitch);
                wantYaw = Mathf.Clamp(wantYaw, -Turrets.YawLimit, Turrets.YawLimit);
                wantPitch = Mathf.Clamp(wantPitch, -Turrets.PitchDown, Turrets.PitchUp);
            }
            gun.Yaw = Mathf.MoveTowards(gun.Yaw, wantYaw, TurnRate * Time.deltaTime);
            gun.Pitch = Mathf.MoveTowards(gun.Pitch, wantPitch, TurnRate * Time.deltaTime);
            gun.Rig.Aim(gun.Yaw, gun.Pitch);
            double since = now - zdo.GetLong(gun.ShotKey) / 1e7;
            bool armed = since >= Rearm && ammo != null;
            gun.Rig.Armed?.SetActive(armed);
            gun.Rig.Unarmed?.SetActive(armed == false);
            string bolt = armed ? ammo.m_dropPrefab?.name : null;
            foreach (KeyValuePair<string, GameObject> pair in gun.Rig.Bolts) {
                pair.Value.SetActive(pair.Key == bolt);
            }
            if (owner && aimed && armed && since >= Cooldown && Mathf.Abs(gun.Yaw - wantYaw) < AimTolerance && Mathf.Abs(gun.Pitch - wantPitch) < AimTolerance
                && Clear(gun.Rig.Eye.position, gun.Target)) {
                Shoot(gun, ammo);
            }
        }

        private Character FindTarget(Gun gun) {
            float range = ValConfig.TurretRange.Value;
            Vector3 pivot = gun.Rig.Root.position;
            Character best = null;
            float bestDistance = range;
            foreach (Character c in Character.GetAllCharacters()) {
                if (Hostile(c) == false) {
                    continue;
                }
                Vector3 point = c.GetCenterPoint();
                float distance = Vector3.Distance(pivot, point);
                if (distance >= bestDistance) {
                    continue;
                }
                (float yaw, float pitch) = Angles(gun.Rig, point);
                if (InArc(yaw, pitch) == false || Clear(pivot, c) == false) {
                    continue;
                }
                best = c;
                bestDistance = distance;
            }
            return best;
        }

        private bool Clear(Vector3 from, Character target) {
            Vector3 to = target.GetCenterPoint();
            Vector3 d = to - from;
            foreach (RaycastHit hit in Physics.RaycastAll(from, d.normalized, d.magnitude, solidMask)) {
                Character c = hit.collider.GetComponentInParent<Character>();
                if (c == target || (c != null && c.IsPlayer() == false)) {
                    continue;
                }
                return false;
            }
            return true;
        }

        private static float Speed(ItemDrop.ItemData ammo) => ammo.m_shared.m_attack.m_projectileVel > 0f ? ammo.m_shared.m_attack.m_projectileVel : NoVelocitySpeed;

        // Where to point for the missile to meet the target: ahead of it by its speed against the ship's over the
        // flight, and above it by what the missile falls on the way.
        private Vector3 AimPoint(Gun gun, Character target, ItemDrop.ItemData ammo) {
            Vector3 from = gun.Rig.Root.position;
            Vector3 point = target.GetCenterPoint();
            if (ammo == null) {
                return point;
            }
            float speed = Speed(ammo);
            float gravity = ammo.m_shared.m_attack.m_attackProjectile?.GetComponent<Projectile>()?.m_gravity ?? 0f;
            Vector3 relative = target.GetVelocity() - (body != null ? body.GetPointVelocity(from) : Vector3.zero);
            Vector3 aim = point;
            for (int i = 0; i < 2; i++) {
                float t = Vector3.Distance(from, aim) / speed;
                aim = point + relative * t + Vector3.up * (0.5f * gravity * t * t);
            }
            return aim;
        }

        internal ItemDrop.ItemData NextAmmo(int level) {
            if (ValConfig.TurretsNeedAmmo.Value == false) {
                return FreeMissile(level);
            }
            Inventory inventory = Hold?.GetInventory();
            if (inventory == null) {
                return null;
            }
            List<ItemDrop.ItemData> items = inventory.GetAllItemsInGridOrder();
            foreach (string kind in AmmoKinds) {
                ItemDrop.ItemData found = items.FirstOrDefault(i => i.m_shared.m_ammoType == kind && i.m_shared.m_attack.m_attackProjectile != null
                    && (i.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Ammo || i.m_shared.m_itemType == ItemDrop.ItemData.ItemType.AmmoNonEquipable));
                if (found != null) {
                    return found;
                }
            }
            return null;
        }

        private static readonly Dictionary<string, ItemDrop.ItemData> freeMissiles = new Dictionary<string, ItemDrop.ItemData>();

        // An item prefab's data has no drop prefab until an item is made from it, and the hold's items name theirs.
        private static ItemDrop.ItemData FreeMissile(int level) {
            string name = FreeMissiles[Mathf.Clamp(level, 0, FreeMissiles.Length - 1)];
            if (freeMissiles.TryGetValue(name, out ItemDrop.ItemData item) == false) {
                GameObject prefab = ObjectDB.instance?.GetItemPrefab(name);
                item = prefab?.GetComponent<ItemDrop>()?.m_itemData.Clone();
                if (item == null) {
                    return null;
                }
                item.m_dropPrefab = prefab;
                freeMissiles[name] = item;
            }
            return item;
        }

        internal int AmmoCount() {
            Inventory inventory = Hold?.GetInventory();
            return inventory == null ? 0 : inventory.GetAllItems().Where(i => AmmoKinds.Contains(i.m_shared.m_ammoType)
                && (i.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Ammo || i.m_shared.m_itemType == ItemDrop.ItemData.ItemType.AmmoNonEquipable)).Sum(i => i.m_stack);
        }

        private void Shoot(Gun gun, ItemDrop.ItemData ammo) {
            Transform eye = gun.Rig.Eye;
            GameObject prefab = ammo.m_shared.m_attack.m_attackProjectile;
            GameObject shot = Instantiate(prefab, eye.position, eye.rotation);
            HitData hit = new HitData {
                m_toolTier = (short)ammo.m_shared.m_toolTier,
                m_pushForce = ammo.m_shared.m_attackForce,
                m_backstabBonus = ammo.m_shared.m_backstabBonus,
                m_staggerMultiplier = ammo.m_shared.m_attack.m_staggerMultiplier,
                m_statusEffectHash = ammo.m_shared.m_attackStatusEffect ? ammo.m_shared.m_attackStatusEffect.NameHash() : 0,
                m_blockable = ammo.m_shared.m_blockable,
                m_dodgeable = ammo.m_shared.m_dodgeable,
                m_skill = ammo.m_shared.m_skillType,
                m_itemWorldLevel = (byte)Game.m_worldLevel,
                m_hitType = HitData.HitType.Turret,
            };
            hit.m_damage.Add(ammo.GetDamage());
            Vector3 velocity = eye.forward * Speed(ammo) + (body != null ? body.GetPointVelocity(eye.position) : Vector3.zero);
            Turret ballista = SiegeLooks.Ballista;
            shot.GetComponent<IProjectile>()?.Setup(null, velocity, ballista != null ? ballista.m_hitNoise : 10f, hit, null, ammo);
            ballista?.m_shootEffect.Create(eye.position, eye.rotation);
            if (ValConfig.TurretsNeedAmmo.Value) {
                Hold.GetInventory().RemoveItem(ammo, 1);
            }
            nview.GetZDO().Set(gun.ShotKey, ZNet.instance.GetTime().Ticks);
            gun.Shots++;
        }

        private void UpdateSling(bool owner) {
            ZDO zdo = nview.GetZDO();
            sling.Yaw = Mathf.MoveTowards(sling.Yaw, zdo.GetFloat(YawKey), CatapultTurnRate * Time.deltaTime);
            sling.Rig.Yaw.localRotation = Quaternion.Euler(0f, sling.Yaw, 0f);
            Catapult catapult = SiegeLooks.Catapult;
            string load = zdo.GetString(LoadKey);
            long shotAt = zdo.GetLong(CatShotKey);
            float swing = catapult != null ? catapult.m_armAnimationTime : 8f;
            float t = shotAt == 0 ? -1f : (float)((ZNet.instance.GetTime().Ticks - shotAt) / 1e7);
            bool swinging = t >= 0f && t < swing;
            if (sling.Rider != null) {
                UpdateRider(catapult, swinging && t / swing > catapult.m_releaseAnimationTime);
            }
            if (catapult != null) {
                float turned = swinging ? catapult.m_armAnimation.Evaluate(t / swing) * catapult.m_armAnimationDegrees : 0f;
                sling.Rig.Arm.localEulerAngles = new Vector3(sling.Rig.ArmRest.x + turned, sling.Rig.ArmRest.y, sling.Rig.ArmRest.z);
                if (owner && swinging && string.IsNullOrEmpty(load) == false && t / swing > catapult.m_releaseAnimationTime && sling.Released != shotAt) {
                    sling.Released = shotAt;
                    Throw(catapult, load);
                    zdo.Set(LoadKey, "");
                    load = "";
                }
            }
            ShowLoad(load);
        }

        // The catapult turns to where its rider looks, and lets go of them where it would let go of a load.
        private void UpdateRider(Catapult catapult, bool released) {
            Player rider = sling.Rider;
            if (rider.GetAttachPoint() != sling.Rig.Seat) {
                sling.Rider = null;
                return;
            }
            if (released) {
                sling.Rider = null;
                Vector3 velocity = sling.Rig.Frame.TransformDirection(sling.Rig.Force).normalized * catapult.m_launchForce + body.GetPointVelocity(rider.transform.position);
                rider.AttachStop();
                rider.ForceJump(velocity);
                rider.StandUpOnNextGround();
                catapult.m_shootReleaseEffect.Create(sling.Rig.Load.position, Quaternion.LookRotation(velocity));
                return;
            }
            if (Swinging) {
                return;
            }
            Aim(rider);
            if (Time.time > sling.Boarded + 0.5f && rider.TakeInput() && (ZInput.GetButtonDown("Use") || ZInput.GetButtonDown("JoyUse"))) {
                Fire();
            }
        }

        internal bool Board(Player player) {
            if (string.IsNullOrEmpty(Loaded) == false || Swinging || Manned) {
                player.Message(MessageHud.MessageType.Center, "$sb_msg_catapultloaded");
                return false;
            }
            player.AttachStart(sling.Rig.Seat, gameObject, hideWeapons: true, isBed: false, onShip: true, "attach_chair", Vector3.zero);
            player.Message(MessageHud.MessageType.Center, "$sb_msg_catapultaboard");
            sling.Rider = player;
            sling.Boarded = Time.time;
            return true;
        }

        private bool Manned => Player.GetClosestPlayer(sling.Rig.Seat.position, InBucket) != null;

        internal bool Swinging {
            get {
                long shotAt = nview.GetZDO().GetLong(CatShotKey);
                float swing = SiegeLooks.Catapult != null ? SiegeLooks.Catapult.m_armAnimationTime : 8f;
                return shotAt != 0 && (ZNet.instance.GetTime().Ticks - shotAt) / 1e7 < swing;
            }
        }

        internal string Loaded => nview.GetZDO().GetString(LoadKey);

        private void ShowLoad(string load) {
            if (sling.Shown == load) {
                return;
            }
            sling.Shown = load;
            if (sling.Visual != null) {
                Destroy(sling.Visual);
            }
            GameObject item = string.IsNullOrEmpty(load) ? null : ObjectDB.instance.GetItemPrefab(load);
            GameObject attach = item != null ? ItemStand.GetAttachPrefab(item) : null;
            if (attach == null) {
                return;
            }
            sling.Visual = Instantiate(ItemStand.GetAttachGameObject(attach), sling.Rig.Load);
            sling.Visual.transform.localPosition = Vector3.zero;
            foreach (Collider collider in sling.Visual.GetComponentsInChildren<Collider>(true)) {
                Destroy(collider);
            }
        }

        // As the game's catapult throws: one of its own payloads flies as that payload and hurts what it lands on,
        // anything else flies as the catapult's stone carrying that thing's look, and drops where it lands.
        private void Throw(Catapult catapult, string load) {
            ItemDrop.ItemData loaded = ObjectDB.instance.GetItemPrefab(load)?.GetComponent<ItemDrop>()?.m_itemData;
            if (loaded == null) {
                return;
            }
            bool included = catapult.m_includeItemsOverride.Any(x => x.m_itemData.m_shared.m_name == loaded.m_shared.m_name);
            Projectile prefab = catapult.m_projectile;
            if ((catapult.m_onlyUseIncludedProjectiles == false || included) && loaded.m_shared.m_attack.m_attackProjectile?.GetComponent<Projectile>() is Projectile own) {
                prefab = own;
            }
            ItemDrop.ItemData payload = catapult.m_defaultAmmo.m_itemData;
            Transform shoot = sling.Rig.Shoot;
            Projectile shot = Instantiate(prefab, shoot.position, shoot.rotation);
            HitData hit = new HitData();
            if (prefab == catapult.m_projectile) {
                if (shot.m_visual != null) {
                    shot.m_visual.gameObject.SetActive(false);
                    Collider collider = shot.m_visual.GetComponentInChildren<Collider>();
                    if (collider != null) {
                        collider.enabled = false;
                    }
                }
                shot.GetComponent<ZNetView>().GetZDO().Set(ZDOVars.s_visual, load);
                if (catapult.m_onlyIncludedItemsDealDamage == false || included) {
                    Fill(hit, payload);
                }
            } else if (catapult.m_onlyIncludedItemsDealDamage == false || included) {
                Fill(hit, loaded);
                hit.m_itemLevel = (short)loaded.m_quality;
                hit.m_itemWorldLevel = (byte)loaded.m_worldLevel;
                hit.m_hitType = HitData.HitType.Catapult;
            }
            Vector3 force = sling.Rig.Frame.TransformDirection(sling.Rig.Force);
            Vector3 velocity = force * payload.m_shared.m_attack.m_projectileVel * Random.Range(1f, 1f + catapult.m_shootVelocityVariation)
                + (body != null ? body.GetPointVelocity(shoot.position) : Vector3.zero);
            shot.m_respawnItemOnHit = included == false;
            shot.Setup(null, velocity, catapult.m_hitNoise, hit, loaded, payload);
            catapult.m_shootReleaseEffect.Create(sling.Rig.Load.position, Quaternion.LookRotation(force));
            sling.Throws++;
        }

        private static void Fill(HitData hit, ItemDrop.ItemData item) {
            hit.m_toolTier = (short)item.m_shared.m_toolTier;
            hit.m_pushForce = item.m_shared.m_attackForce;
            hit.m_backstabBonus = item.m_shared.m_backstabBonus;
            hit.m_staggerMultiplier = item.m_shared.m_attack.m_staggerMultiplier;
            hit.m_damage.Add(item.GetDamage());
            hit.m_statusEffectHash = item.m_shared.m_attackStatusEffect ? item.m_shared.m_attackStatusEffect.NameHash() : 0;
            hit.m_blockable = item.m_shared.m_blockable;
            hit.m_dodgeable = item.m_shared.m_dodgeable;
            hit.m_skill = item.m_shared.m_skillType;
        }

        // The game's catapult's own rule for what fits in its bucket.
        internal static bool CanLoad(ItemDrop.ItemData item) {
            Catapult catapult = SiegeLooks.Catapult;
            if (catapult == null || item?.m_dropPrefab == null) {
                return false;
            }
            if (catapult.m_includeItemsOverride.Any(x => x.m_itemData.m_shared.m_name == item.m_shared.m_name)) {
                return true;
            }
            if (catapult.m_onlyUseIncludedProjectiles && ItemStand.GetAttachPrefab(item.m_dropPrefab) == null) {
                return false;
            }
            bool listed = catapult.m_includeExcludeTypesList.Contains(item.m_shared.m_itemType);
            if (catapult.m_defaultIncludeAndListExclude == listed) {
                return false;
            }
            return catapult.m_excludeItemsOverride.Any(x => x.m_itemData.m_shared.m_name == item.m_shared.m_name) == false;
        }

        // Asks for the catapult to be turned to the way `user` looks.
        internal void Aim(Humanoid user) {
            Vector3 look = transform.InverseTransformDirection(user.GetLookDir());
            float yaw = Mathf.Clamp(Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg, -Catapults.TurnLimit, Catapults.TurnLimit);
            if (Mathf.Abs(yaw - nview.GetZDO().GetFloat(YawKey)) > FollowBeyond) {
                nview.InvokeRPC(AimRpc, yaw);
            }
        }

        internal bool Load(Humanoid user, ItemDrop.ItemData item) {
            if (CanLoad(item) == false) {
                user.Message(MessageHud.MessageType.Center, "$piece_catapult_wontfit");
                return false;
            }
            if (string.IsNullOrEmpty(Loaded) == false || Swinging) {
                user.Message(MessageHud.MessageType.Center, "$sb_msg_catapultloaded");
                return false;
            }
            if (item.m_equipped) {
                user.UnequipItem(item);
            }
            string name = item.m_dropPrefab.name;
            user.GetInventory().RemoveItem(item, 1);
            SiegeLooks.Catapult?.m_loadItemEffect.Create(sling.Rig.Load.position, sling.Rig.Load.rotation);
            nview.InvokeRPC(LoadRpc, name);
            return true;
        }

        internal void Fire() => nview.InvokeRPC(FireRpc);

        private void RPC_Aim(long sender, float yaw) {
            if (nview.IsOwner()) {
                nview.GetZDO().Set(YawKey, Mathf.Clamp(yaw, -Catapults.TurnLimit, Catapults.TurnLimit));
            }
        }

        private void RPC_Load(long sender, string name) {
            if (nview.IsOwner() == false) {
                return;
            }
            if (sling == null || string.IsNullOrEmpty(Loaded) == false || Swinging) {
                nview.InvokeRPC(sender, RefundRpc, name);
                return;
            }
            nview.GetZDO().Set(LoadKey, name);
        }

        private void RPC_Refund(long sender, string name) {
            Player player = Player.m_localPlayer;
            GameObject prefab = ObjectDB.instance.GetItemPrefab(name);
            if (player == null || prefab == null) {
                return;
            }
            if (player.GetInventory().CanAddItem(prefab, 1)) {
                player.GetInventory().AddItem(prefab, 1);
            } else {
                ItemDrop.DropItem(prefab.GetComponent<ItemDrop>().m_itemData, 1, player.transform.position + player.transform.forward + Vector3.up, Quaternion.identity);
            }
            player.Message(MessageHud.MessageType.Center, "$sb_msg_catapultloaded");
        }

        private void RPC_Fire(long sender) {
            if (nview.IsOwner() == false || sling == null || (string.IsNullOrEmpty(Loaded) && Manned == false) || Swinging) {
                return;
            }
            nview.GetZDO().Set(CatShotKey, ZNet.instance.GetTime().Ticks);
            SiegeLooks.Catapult?.m_shootStartEffect.Create(sling.Rig.Load.position, sling.Rig.Load.rotation);
        }

        internal string TurretText(Gun gun) {
            string ammo = ValConfig.TurretsNeedAmmo.Value ? $"\n$sb_turret_ammo {AmmoCount()}" : "";
            ItemDrop.ItemData next = NextAmmo(gun.Spot.Level);
            string loaded = next != null ? $"\n$sb_turret_loaded {next.m_shared.m_name}" : "\n$sb_turret_noammo";
            string target = gun.Target != null && gun.Target.IsDead() == false ? $"\n$sb_turret_target {gun.Target.m_name}" : "";
            return Localization.instance.Localize($"$sb_piece_turret{ammo}{loaded}{target}");
        }

        internal string CatapultText(bool fire) {
            string load = Loaded;
            bool manned = Manned;
            string shown = string.IsNullOrEmpty(load) == false ? $"$sb_cat_loaded {ObjectDB.instance.GetItemPrefab(load)?.GetComponent<ItemDrop>()?.m_itemData.m_shared.m_name}"
                : manned ? "$sb_cat_manned" : "$sb_cat_empty";
            string use = fire == false ? "\n[<color=yellow><b>$KEY_Use</b></color>] $sb_cat_aim"
                : Swinging ? ""
                : string.IsNullOrEmpty(load) && manned == false ? "\n[<color=yellow><b>$KEY_AltPlace + $KEY_Use</b></color>] $sb_cat_board"
                : "\n[<color=yellow><b>$KEY_Use</b></color>] $sb_cat_fire";
            return Localization.instance.Localize($"$sb_piece_catapult\n{shown}{use}\n$sb_cat_loadhint");
        }
    }

    internal sealed class GunControl : MonoBehaviour, Hoverable, Interactable {
        private ShipGuns guns;
        private ShipGuns.Gun gun;
        private ShipGuns.Sling sling;
        private bool fire;

        internal void Init(ShipGuns owner, ShipGuns.Gun turret, ShipGuns.Sling catapult, bool fire = false) {
            guns = owner;
            gun = turret;
            sling = catapult;
            this.fire = fire;
        }

        public string GetHoverText() => gun != null ? guns.TurretText(gun) : guns.CatapultText(fire);

        public string GetHoverName() => gun != null ? "$sb_piece_turret" : "$sb_piece_catapult";

        public float GetHoverOffset() => 0f;

        public bool Interact(Humanoid user, bool hold, bool alt) {
            if (sling == null) {
                return false;
            }
            if (fire == false) {
                guns.Aim(user);
                return true;
            }
            if (hold) {
                return false;
            }
            if (alt) {
                return user is Player player && guns.Board(player);
            }
            guns.Fire();
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) => sling != null && guns.Load(user, item);
    }
}
