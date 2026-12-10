using HarmonyLib;
using Jotunn.Entities;
using Jotunn.Managers;
using Shipbuilder.modules.Ships;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Shipbuilder.modules.Blueprints {

    // Gets a launched ship's blueprint by hash: from memory, from the disk cache, from the store when this
    // machine is the server, or else by asking the server. The hash names the content, so a cached blueprint
    // never goes stale.
    internal static class BlueprintClient {
        private const float Timeout = 20f;

        private static CustomRPC rpc;
        private static readonly Dictionary<long, Blueprint> cache = new Dictionary<long, Blueprint>();
        private static readonly Dictionary<long, (float since, List<Action<Blueprint>> callbacks)> pending =
            new Dictionary<long, (float, List<Action<Blueprint>>)>();

        private static string CacheDir => Path.Combine(BepInEx.Paths.CachePath, Shipbuilder.PluginName);

        internal static void Register() {
            rpc = NetworkManager.Instance.AddRPC("SB_BlueprintRPC", OnServerReceive, OnClientReceive);
        }

        internal static bool IsPending(long hash) {
            return pending.TryGetValue(hash, out var p) && Time.time - p.since < Timeout;
        }

        internal static void Request(long hash, Action<Blueprint> done) {
            if (cache.TryGetValue(hash, out Blueprint known)) {
                done(known);
                return;
            }
            Blueprint found = ZNet.instance != null && ZNet.instance.IsServer() ? BlueprintStore.Get(hash) : FromDisk(hash);
            if (found != null) {
                Keep(found);
                done(found);
                return;
            }
            if (pending.TryGetValue(hash, out var waiting)) {
                waiting.callbacks.Add(done);
                if (Time.time - waiting.since < Timeout) {
                    return;
                }
                pending[hash] = (Time.time, waiting.callbacks);
            } else {
                pending[hash] = (Time.time, new List<Action<Blueprint>> { done });
            }
            ZPackage pkg = new ZPackage();
            pkg.Write(hash);
            rpc.SendPackage(ZRoutedRpc.instance.GetServerPeerID(), pkg);
        }

        private static IEnumerator OnServerReceive(long sender, ZPackage pkg) {
            long hash = pkg.ReadLong();
            ZPackage reply = new ZPackage();
            reply.Write(hash);
            reply.Write(BlueprintStore.GetBytes(hash) ?? new byte[0]);
            rpc.SendPackage(sender, reply);
            yield break;
        }

        private static IEnumerator OnClientReceive(long sender, ZPackage pkg) {
            long hash = pkg.ReadLong();
            Blueprint bp = Blueprint.Read(pkg.ReadByteArray());
            if (bp != null && bp.Hash != hash) {
                Logger.LogWarning($"The server sent a blueprint that does not match {hash:x16}; ignoring it.");
                bp = null;
            }
            if (bp == null) {
                Logger.LogWarning($"The server has no blueprint {hash:x16}; that ship cannot be shown.");
            } else {
                Keep(bp);
                ToDisk(bp);
            }
            if (pending.TryGetValue(hash, out var waiting)) {
                pending.Remove(hash);
                foreach (Action<Blueprint> callback in waiting.callbacks) {
                    try {
                        callback(bp);
                    } catch (Exception e) {
                        Logger.LogError($"Building a ship from its blueprint failed: {e}");
                    }
                }
            }
            yield break;
        }

        private static void Keep(Blueprint bp) => cache[bp.Hash] = bp;

        private static Blueprint FromDisk(long hash) {
            try {
                string path = Path.Combine(CacheDir, $"{hash:x16}.sbp");
                if (File.Exists(path) == false) {
                    return null;
                }
                Blueprint bp = Blueprint.Read(File.ReadAllBytes(path));
                return bp != null && bp.Hash == hash ? bp : null;
            } catch (Exception e) {
                Logger.LogDebug($"Could not read cached blueprint {hash:x16}: {e.Message}");
                return null;
            }
        }

        private static void ToDisk(Blueprint bp) {
            try {
                Directory.CreateDirectory(CacheDir);
                File.WriteAllBytes(Path.Combine(CacheDir, $"{bp.Hash:x16}.sbp"), bp.Bytes);
            } catch (Exception e) {
                Logger.LogDebug($"Could not cache blueprint {bp.Hash:x16}: {e.Message}");
            }
        }

        // Spawning or teleporting waits for the area's objects to load. Waiting a little longer for the
        // blueprints of ships close by means nobody lands in the sea where a deck should be.
        [HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.IsAreaReady))]
        private static class AreaReadyPatch {
            private static void Postfix(Vector3 point, ref bool __result) {
                if (__result == false || pending.Count == 0) {
                    return;
                }
                foreach (BakedShip ship in BakedShip.Instances) {
                    if (ship.WaitingForBlueprint && IsPending(ship.BlueprintHash)
                        && Vector3.Distance(ship.transform.position, point) < 64f) {
                        __result = false;
                        return;
                    }
                }
            }
        }
    }
}
