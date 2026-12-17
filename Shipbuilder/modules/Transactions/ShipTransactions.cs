using HarmonyLib;
using Shipbuilder.modules.Blueprints;
using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using Shipbuilder.modules.Ships;
using Shipbuilder.modules.Slipways;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Transactions {

    // Launch and haul-out run on the server, one request at a time, from the world's saved data alone: the
    // server has every object's data but, on a dedicated server, no loaded pieces. Each request ends with
    // exactly one ship or one set of pieces, even when two players press the button together.
    internal static class ShipTransactions {
        private const string LaunchRpc = "SB_Launch";
        private const string HaulOutRpc = "SB_HaulOut";
        private const string ResultRpc = "SB_Result";
        // A destroyed object only disappears from the server's lists at the end of the frame, so a slipway
        // just used is left alone for a moment.
        private const float Cooldown = 2f;

        private static readonly Dictionary<ZDOID, float> lastUse = new Dictionary<ZDOID, float>();

        [HarmonyPatch(typeof(Game), "Start")]
        private static class RegisterPatch {
            private static void Postfix() {
                lastUse.Clear();
                ZRoutedRpc.instance.Register<ZDOID>(LaunchRpc, RPC_Launch);
                ZRoutedRpc.instance.Register<ZDOID, ZDOID>(HaulOutRpc, RPC_HaulOut);
                ZRoutedRpc.instance.Register<string>(ResultRpc, RPC_Result);
                if (ZNet.instance.IsServer()) {
                    ZDOMan.instance.m_onZDODestroyed += BlueprintStore.OnZDODestroyed;
                }
            }
        }

        // Where a ship of this length and draft comes to float when its slide is over: stern clear of the end of
        // the slipway's ramp, which a deep hull would otherwise rest on, keel along the slipway's line.
        internal static Vector3 LaunchPoint(Vector3 slipwayPos, Quaternion slipwayRot, Slipway size, float length, float draft) {
            Vector3 p = slipwayPos + slipwayRot * new Vector3(0f, 0f, size.Length * 0.5f + SlipwayGeometry.RampLength(size) + 2f + length * 0.5f);
            p.y = ZoneSystem.instance.m_waterLevel - draft;
            return p;
        }

        // A ship can be hauled out while its middle is this close to the slipway's water end: a little further out
        // than it floats when launched.
        private static float HaulOutReach(Slipway size, float length) => length * 0.5f + SlipwayGeometry.RampLength(size) + 7f;

        // From where the ship stands on the slipway, with its middle at `center` along it, to its launch point.
        private static LaunchSlide SlideFor(ZDO slipway, Slipway size, float center, ShipStats stats) {
            Vector3 origin = slipway.GetPosition();
            Quaternion rotation = slipway.GetRotation();
            Vector3 afloat = Quaternion.Inverse(rotation) * (LaunchPoint(origin, rotation, size, stats.Length, stats.Draft) - origin);
            return new LaunchSlide {
                Start = ZNet.instance.GetTimeSeconds(),
                Origin = origin,
                Yaw = rotation.eulerAngles.y,
                FromZ = center,
                KeelY = size.KeelTop,
                EdgeZ = size.Length * 0.5f,
                ToZ = afloat.z,
                ToY = afloat.y,
                Length = stats.Length,
            };
        }

        internal static void RequestLaunch(Slipway slipway) {
            ShipStats stats = slipway.Stats;
            if (stats == null || stats.CanLaunch == false) {
                Player.m_localPlayer?.Message(MessageHud.MessageType.Center, stats?.Problems.FirstOrDefault() ?? "$sb_problem_nokeel");
                return;
            }
            if (DeepEnough(slipway, stats) == false) {
                Logger.LogInfo("Launch refused: the water off the slipway is too shallow for this ship.");
                Player.m_localPlayer?.Message(MessageHud.MessageType.Center, "$sb_msg_shallow");
                return;
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.instance.GetServerPeerID(), LaunchRpc, slipway.Id);
        }

        // Only a client has the terrain loaded, so it checks the water ahead before asking the server.
        private static bool DeepEnough(Slipway slipway, ShipStats stats) {
            Vector3 center = LaunchPoint(slipway.transform.position, slipway.transform.rotation, slipway, stats.Length, stats.Draft);
            float keelBottom = center.y - 0.3f - slipway.Model.Keels.Max(k => k.Shape.KeelSize);
            for (float z = -stats.Length * 0.5f; z <= stats.Length * 0.5f; z += 1f) {
                foreach (float x in new[] { -stats.Beam * 0.4f, 0f, stats.Beam * 0.4f }) {
                    Vector3 p = center + slipway.transform.rotation * new Vector3(x, 0f, z);
                    if (ZoneSystem.instance.GetGroundHeight(p) > keelBottom) {
                        return false;
                    }
                }
            }
            return true;
        }

        internal static void RequestHaulOut(Slipway slipway) {
            Vector3 end = slipway.transform.position + slipway.transform.forward * (slipway.Length * 0.5f);
            BakedShip ship = BakedShip.Instances
                .Where(s => s.Nview.IsValid())
                .OrderBy(s => Vector3.Distance(s.transform.position, end))
                .FirstOrDefault(s => Vector3.Distance(s.transform.position, end) < HaulOutReach(slipway, s.Header.Length));
            if (ship == null) {
                Player.m_localPlayer?.Message(MessageHud.MessageType.Center, "$sb_msg_noship");
                return;
            }
            ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.instance.GetServerPeerID(), HaulOutRpc, slipway.Id, ship.Nview.GetZDO().m_uid);
        }

        private static void RPC_Result(long sender, string message) {
            Player.m_localPlayer?.Message(MessageHud.MessageType.Center, message);
        }

        private static void Reply(long target, string message) {
            if (target == ZDOMan.GetSessionID()) {
                RPC_Result(target, message);
            } else {
                ZRoutedRpc.instance.InvokeRoutedRPC(target, ResultRpc, message);
            }
        }

        private static void RPC_Launch(long sender, ZDOID slipwayId) {
            if (ZNet.instance.IsServer() == false) {
                return;
            }
            string error;
            try {
                error = Launch(sender, slipwayId);
            } catch (System.Exception e) {
                Logger.LogError($"Launch failed: {e}");
                error = "$sb_msg_failed";
            }
            if (error != null) {
                Logger.LogInfo($"Launch refused: {Localization.instance.Localize(error)}");
            }
            Reply(sender, error ?? "$sb_msg_launched");
        }

        private static void RPC_HaulOut(long sender, ZDOID slipwayId, ZDOID shipId) {
            if (ZNet.instance.IsServer() == false) {
                return;
            }
            string error;
            try {
                error = HaulOut(slipwayId, shipId);
            } catch (System.Exception e) {
                Logger.LogError($"Haul-out failed: {e}");
                error = "$sb_msg_failed";
            }
            if (error != null) {
                Logger.LogInfo($"Haul-out refused: {Localization.instance.Localize(error)}");
            }
            Reply(sender, error ?? "$sb_msg_hauledout");
        }

        private static bool Claim(ZDOID slipwayId) {
            if (lastUse.TryGetValue(slipwayId, out float at) && Time.time - at < Cooldown) {
                return false;
            }
            lastUse[slipwayId] = Time.time;
            return true;
        }

        private static Slipway SizeOf(ZDO slipway) => ZNetScene.instance.GetPrefab(slipway.GetPrefab())?.GetComponent<Slipway>();

        private static Vector3 ToLocal(ZDO frame, Vector3 world) => Quaternion.Inverse(frame.GetRotation()) * (world - frame.GetPosition());

        // The pieces standing in a slipway's build box, read from the world's data.
        internal static List<(ZDO zdo, PartRecord record)> PartsOn(ZDO slipway, Slipway size) {
            List<ZDO> near = new List<ZDO>();
            ZDOMan.instance.FindSectorObjects(ZoneSystem.GetZone(slipway.GetPosition()), new SimulationDistance(1, 0), near);
            List<(ZDO, PartRecord)> parts = new List<(ZDO, PartRecord)>();
            foreach (ZDO zdo in near) {
                PartDef def = PartCatalog.Get(zdo.GetPrefab());
                if (def == null) {
                    continue;
                }
                Vector3 local = ToLocal(slipway, zdo.GetPosition());
                if (Mathf.Abs(local.x) > size.Width * 0.5f + 0.05f || local.y < -0.05f || local.y > size.Height + 0.05f
                    || Mathf.Abs(local.z) > size.Length * 0.5f + 0.05f) {
                    continue;
                }
                float maxHealth = ShipStats.PieceHealth(def);
                parts.Add((zdo, new PartRecord {
                    Def = def,
                    Shape = def.Shape,
                    X = def.FreeX ? local.x : 0f,
                    Z = local.z,
                    Creator = zdo.GetLong(ZDOVars.s_creator),
                    CreatorIndex = zdo.GetInt(ZDOVars.s_creatorIndex, -1),
                    HealthFraction = Mathf.Clamp01(zdo.GetFloat(ZDOVars.s_health, maxHealth) / maxHealth),
                    Look = zdo.GetInt(ShipPart.LookKey),
                }));
            }
            return parts;
        }

        private static bool PlayerInside(System.Func<Vector3, bool> inside) {
            return ZNet.instance.GetAllCharacterZDOS().Any(c => inside(c.GetPosition()));
        }

        private static string Launch(long sender, ZDOID slipwayId) {
            ZDO slipway = ZDOMan.instance.GetZDO(slipwayId);
            Slipway size = slipway == null ? null : SizeOf(slipway);
            if (size == null) {
                return "$sb_msg_noslipway";
            }
            if (Claim(slipwayId) == false) {
                return "$sb_msg_busy";
            }
            List<(ZDO zdo, PartRecord record)> parts = PartsOn(slipway, size);
            ShipModel model = new ShipModel(parts.Select(p => p.record));
            ShipStats stats = ShipStats.Compute(model, ValConfig.MaxPartsPerShip.Value);
            if (stats.CanLaunch == false) {
                return stats.Problems[0];
            }
            List<(ZDO zdo, PartRecord record)> stores = parts.Where(p => p.record.Def.Stores).OrderBy(p => p.record.Z).ThenBy(p => p.record.X).ToList();
            if (stores.Any(b => b.zdo.GetInt(ZDOVars.s_inUse) == 1)) {
                return "$sb_problem_barrelopen";
            }
            float halfBeam = stats.Beam * 0.5f + 0.2f;
            if (PlayerInside(world => {
                Vector3 local = ToLocal(slipway, world);
                return Mathf.Abs(local.x) < halfBeam && local.z > model.SternTip - 0.2f && local.z < model.BowTip + 0.2f
                    && local.y > size.KeelTop - 0.3f;
            })) {
                return "$sb_problem_onboard";
            }

            Inventory hold = new Inventory(ShipCargo.HoldName, null, ShipStats.HoldWidth, Mathf.Max(1, stats.HoldRows));
            foreach ((ZDO zdo, PartRecord record) in stores) {
                Inventory store = ShipCargo.Read(zdo, record.Def.NameToken, record.Def.StorageWidth, record.Def.StorageHeight);
                ShipCargo.Move(store, new[] { hold });
                if (store.NrOfItems() > 0) {
                    return "$sb_problem_cargo";
                }
            }

            Blueprint blueprint = Blueprint.From(model);
            ShipHeader header = ShipHeader.From(model, stats);
            LaunchSlide slide = SlideFor(slipway, size, model.Center, stats);
            slide.At(slide.Start, out Vector3 position, out Quaternion rotation, out _);
            BlueprintStore.Ensure(blueprint, slipway.GetPosition());
            CreateShip(sender, position, rotation, blueprint, header, stats, MainBuilder(model), hold, slide);

            long self = ZDOMan.GetSessionID();
            foreach ((ZDO zdo, _) in parts) {
                zdo.SetOwner(self);
                ZDOMan.instance.DestroyZDO(zdo);
            }
            Logger.LogInfo($"Launched a ship of {parts.Count} pieces ({stats.Length:0.0} x {stats.Beam:0.0} m, blueprint {blueprint.Hash:x16}) with {hold.NrOfItems()} stacks in a hold of {hold.GetWidth() * hold.GetHeight()}; it slides into the water in {slide.Duration:0.0} s.");
            return null;
        }

        // A piece with no builder gives back only a third of its materials, so the ship carries the name of
        // whoever built most of it.
        private static long MainBuilder(ShipModel model) {
            return model.Parts.Where(p => p.Creator != 0L).GroupBy(p => p.Creator)
                .OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault();
        }

        private static void CreateShip(long sender, Vector3 position, Quaternion rotation, Blueprint blueprint, ShipHeader header, ShipStats stats, long builder, Inventory hold, LaunchSlide slide) {
            int prefab = ShipPrefab.PrefabName.GetStableHashCode();
            ZDO zdo = ZDOMan.instance.CreateNewZDO(position, prefab);
            zdo.SetPrefab(prefab);
            zdo.Persistent = true;
            zdo.Distant = false;
            zdo.Type = ZDO.ObjectType.Prioritized;
            zdo.SetRotation(rotation);

            zdo.Set(ZNetView.CustomFieldsStr, true);
            zdo.Set(ZNetView.CustomFieldsStr + nameof(Ship), true);
            foreach (KeyValuePair<string, float> field in ShipHeader.ShipFields(header, stats)) {
                zdo.Set($"{nameof(Ship)}.{field.Key}", field.Value);
            }
            zdo.Set($"{nameof(Ship)}.{nameof(Ship.m_ashlandsReady)}", stats.AshlandsReady);
            zdo.Set(ZNetView.CustomFieldsStr + nameof(WearNTear), true);
            zdo.Set($"{nameof(WearNTear)}.{nameof(WearNTear.m_health)}", stats.MaxHealth);
            zdo.Set($"{nameof(WearNTear)}.{nameof(WearNTear.m_ashDamageImmune)}", stats.AshlandsReady);
            zdo.Set(ZDOVars.s_health, stats.Health);
            zdo.Set(ZNetView.CustomFieldsStr + nameof(Container), true);
            zdo.Set($"{nameof(Container)}.{nameof(Container.m_width)}", hold.GetWidth());
            zdo.Set($"{nameof(Container)}.{nameof(Container.m_height)}", hold.GetHeight());
            if (hold.NrOfItems() > 0) {
                zdo.Set(ZDOVars.s_items, ShipCargo.Bytes(hold));
            }

            if (builder != 0L) {
                zdo.Set(ZDOVars.s_creator, builder);
            }
            zdo.Set(ShipHeader.BlueprintKey, blueprint.Hash);
            zdo.Set(ShipHeader.Key, header.ToBytes());
            zdo.Set(LaunchSlide.Key, slide.ToBytes());
            // A ship's owner simulates it, and ownership only moves on from an owner that has a player
            // nearby, which a dedicated server never has: the player who launched it sails it first.
            if (sender != ZDOMan.GetSessionID()) {
                zdo.SetOwner(sender);
            }
        }

        private static string HaulOut(ZDOID slipwayId, ZDOID shipId) {
            ZDO slipway = ZDOMan.instance.GetZDO(slipwayId);
            Slipway size = slipway == null ? null : SizeOf(slipway);
            if (size == null) {
                return "$sb_msg_noslipway";
            }
            ZDO ship = ZDOMan.instance.GetZDO(shipId);
            if (ship == null || ship.GetPrefab() != ShipPrefab.PrefabName.GetStableHashCode()) {
                return "$sb_msg_noship";
            }
            if (Claim(slipwayId) == false) {
                return "$sb_msg_busy";
            }
            if (ship.GetInt(ZDOVars.s_inUse) == 1) {
                return "$sb_msg_holdopen";
            }
            ShipHeader header = ShipHeader.Read(ship.GetByteArray(ShipHeader.Key));
            long hash = ship.GetLong(ShipHeader.BlueprintKey);
            Blueprint blueprint = BlueprintStore.Get(hash);
            if (header == null || blueprint == null) {
                return "$sb_msg_noblueprint";
            }
            Vector3 end = slipway.GetPosition() + slipway.GetRotation() * new Vector3(0f, 0f, size.Length * 0.5f);
            if (Vector3.Distance(ship.GetPosition(), end) > HaulOutReach(size, header.Length)) {
                return "$sb_msg_noship";
            }
            // Over the water only: a ship heaving on storm waves at the slipway's end is stopped.
            Vector3 body = ship.GetVec3(ZDOVars.s_bodyVelHash, Vector3.zero), moved = ship.GetVec3(ZDOVars.s_velHash, Vector3.zero);
            float speed = Mathf.Max(new Vector2(body.x, body.z).magnitude, new Vector2(moved.x, moved.z).magnitude);
            if (speed > 1.5f) {
                return "$sb_msg_moving";
            }
            if (PlayerInside(world => {
                Vector3 local = ToLocal(ship, world);
                return Mathf.Abs(local.x) < header.Beam * 0.5f + 0.5f && Mathf.Abs(local.z) < header.Length * 0.5f + 0.5f
                    && local.y > -1f && local.y < header.Depth + 3f;
            })) {
                return "$sb_msg_aboard";
            }
            if (PartsOn(slipway, size).Count > 0) {
                return "$sb_msg_slipwaybusy";
            }
            if (header.Length > size.Length) {
                return "$sb_msg_toolong";
            }

            float maxHealth = ship.GetFloat($"{nameof(WearNTear)}.{nameof(WearNTear.m_health)}", 1f);
            float fraction = Mathf.Clamp01(ship.GetFloat(ZDOVars.s_health, maxHealth) / Mathf.Max(1f, maxHealth));
            Quaternion rotation = slipway.GetRotation();
            Inventory hold = ShipCargo.Read(ship, ShipCargo.HoldName,
                ship.GetInt($"{nameof(Container)}.{nameof(Container.m_width)}", ShipStats.HoldWidth),
                ship.GetInt($"{nameof(Container)}.{nameof(Container.m_height)}", 1));
            int cargo = hold.NrOfItems();
            List<(ZDO zdo, Inventory inventory)> stores = new List<(ZDO, Inventory)>();
            int lamp = 0;
            foreach (PartRecord record in blueprint.ToModel().Parts) {
                if (record.Def.Role == PartRole.Lantern && ShipLamps.Set(ship, lamp++) is LampMode afloat) {
                    record.Look = (int)afloat;
                }
                Vector3 position = slipway.GetPosition() + rotation * new Vector3(record.X, size.KeelTop, record.Z);
                ZDO part = ZDOMan.instance.CreateNewZDO(position, record.Def.PrefabHash);
                part.SetPrefab(record.Def.PrefabHash);
                part.Persistent = true;
                part.Type = ZDO.ObjectType.Default;
                part.SetRotation(rotation);
                if (record.Creator != 0L) {
                    part.Set(ZDOVars.s_creator, record.Creator);
                    part.Set(ZDOVars.s_creatorIndex, record.CreatorIndex);
                }
                if (fraction < 0.999f) {
                    part.Set(ZDOVars.s_health, ShipStats.PieceHealth(record.Def) * fraction);
                }
                if (record.Look != 0) {
                    part.Set(ShipPart.LookKey, record.Look);
                }
                if (record.Def.Stores) {
                    stores.Add((part, new Inventory(record.Def.NameToken, null, record.Def.StorageWidth, record.Def.StorageHeight)));
                }
            }
            ShipCargo.Move(hold, stores.Select(b => b.inventory).ToList());
            foreach ((ZDO zdo, Inventory inventory) in stores.Where(b => b.inventory.NrOfItems() > 0)) {
                zdo.Set(ZDOVars.s_items, ShipCargo.Bytes(inventory));
            }
            int crates = ShipCargo.SpillIntoCrates(hold, slipway.GetPosition() + rotation * new Vector3(size.Width * 0.5f + 1.5f, 1f, 0f));

            ship.SetOwner(ZDOMan.GetSessionID());
            ZDOMan.instance.DestroyZDO(ship);
            Logger.LogInfo($"Hauled out a ship of {blueprint.Parts.Count} pieces at {fraction:P0} health; {cargo} stacks of cargo went into {stores.Count} barrels and crates on deck and {crates} floating crates.");
            return null;
        }
    }
}
