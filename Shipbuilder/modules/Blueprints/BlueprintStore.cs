using Jotunn.Entities;
using Jotunn.Managers;
using Shipbuilder.modules.Ships;
using System.Collections.Generic;
using UnityEngine;

namespace Shipbuilder.modules.Blueprints {

    // Server side. Each blueprint is kept in its own stationary SB_Blueprint object, left where the ship was
    // launched: a ship's own network data is sent again every time it moves, so it carries only the hash.
    // Object ids change on every world load, so blueprints are found again by hash.
    internal static class BlueprintStore {
        internal const string PrefabName = "SB_Blueprint";
        internal const string BytesKey = "sb_bp";

        private static readonly Dictionary<long, ZDOID> index = new Dictionary<long, ZDOID>();
        private static ZDOMan indexedFor;

        internal static void Register() {
            PrefabManager.OnVanillaPrefabsAvailable += CreatePrefab;
        }

        // An object whose prefab the game does not know is deleted on load, so the blueprint holder must be a
        // registered prefab even though it has nothing to show.
        private static void CreatePrefab() {
            PrefabManager.OnVanillaPrefabsAvailable -= CreatePrefab;
            GameObject go = new GameObject(PrefabName);
            go.transform.SetParent(Parts.PartPrefabs.Container, false);
            ZNetView nview = go.AddComponent<ZNetView>();
            nview.m_persistent = true;
            PrefabManager.Instance.AddPrefab(new CustomPrefab(go, false));
        }

        private static Dictionary<long, ZDOID> Index() {
            if (indexedFor != ZDOMan.instance) {
                index.Clear();
                indexedFor = ZDOMan.instance;
                List<ZDO> zdos = new List<ZDO>();
                int i = 0;
                while (ZDOMan.instance.GetAllZDOsWithPrefabIterative(PrefabName, zdos, ref i) == false) { }
                foreach (ZDO zdo in zdos) {
                    long hash = zdo.GetLong(ShipHeader.BlueprintKey);
                    if (hash != 0L) {
                        index[hash] = zdo.m_uid;
                    }
                }
                Logger.LogDebug($"Found {index.Count} ship blueprints in the world.");
            }
            return index;
        }

        private static ZDO Find(long hash) {
            if (Index().TryGetValue(hash, out ZDOID id)) {
                ZDO zdo = ZDOMan.instance.GetZDO(id);
                if (zdo != null) {
                    return zdo;
                }
                index.Remove(hash);
            }
            return null;
        }

        internal static void Ensure(Blueprint blueprint, Vector3 position) {
            if (Find(blueprint.Hash) != null) {
                return;
            }
            ZDO zdo = ZDOMan.instance.CreateNewZDO(position, PrefabName.GetStableHashCode());
            zdo.SetPrefab(PrefabName.GetStableHashCode());
            zdo.Persistent = true;
            zdo.Type = ZDO.ObjectType.Default;
            zdo.Set(ShipHeader.BlueprintKey, blueprint.Hash);
            zdo.Set(BytesKey, blueprint.Bytes);
            index[blueprint.Hash] = zdo.m_uid;
        }

        internal static byte[] GetBytes(long hash) => Find(hash)?.GetByteArray(BytesKey);

        internal static Blueprint Get(long hash) {
            Blueprint bp = Blueprint.Read(GetBytes(hash));
            return bp != null && bp.Hash == hash ? bp : null;
        }

        // The server hears of every destroyed object, so a ship's blueprint goes once no other ship uses it,
        // whether the ship was wrecked, taken apart or hauled out.
        internal static void OnZDODestroyed(ZDO zdo) {
            if (zdo.GetPrefab() != ShipPrefab.PrefabName.GetStableHashCode()) {
                return;
            }
            long hash = zdo.GetLong(ShipHeader.BlueprintKey);
            if (hash != 0L) {
                ReleaseIfUnused(hash, zdo.m_uid);
            }
        }

        private static void ReleaseIfUnused(long hash, ZDOID except) {
            List<ZDO> ships = new List<ZDO>();
            int i = 0;
            while (ZDOMan.instance.GetAllZDOsWithPrefabIterative(ShipPrefab.PrefabName, ships, ref i) == false) { }
            foreach (ZDO ship in ships) {
                if (ship.m_uid != except && ship.GetLong(ShipHeader.BlueprintKey) == hash) {
                    return;
                }
            }
            ZDO zdo = Find(hash);
            if (zdo != null) {
                zdo.SetOwner(ZDOMan.GetSessionID());
                ZDOMan.instance.DestroyZDO(zdo);
                index.Remove(hash);
            }
        }

        internal static int Count => Index().Count;
    }
}
