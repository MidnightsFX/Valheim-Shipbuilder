using HarmonyLib;
using Shipbuilder.modules.Geometry;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Shipbuilder.modules.Ships {

    // Takes tame animals over a lowered ramp. The game finds its ways over the ground and over built pieces, never over
    // ships, so an animal following a player aboard stops at the water's edge, and one aboard cannot move at all. Near a
    // ramp they are walked over it instead, and aboard they walk straight to the player they follow.
    internal static class Boarding {
        private const float CallReach = 14f;
        private const int MostCalled = 6;
        private const float Patience = 30f;
        // Each called is sent this much further to one side or the other, so that none stops in the way of the next.
        private const float Apart = 1.3f;

        // Animals called over: whether aboard or ashore, and how far to the side of the ramp's line.
        private static readonly Dictionary<MonsterAI, (ShipRamps ship, ShipRamps.Ramp ramp, bool aboard, float along, float until)> called = new Dictionary<MonsterAI, (ShipRamps, ShipRamps.Ramp, bool, float, float)>();

        internal static bool Aboard(BakedShip ship, Vector3 at) {
            ShipModel m = ship.Model;
            if (m == null) {
                return false;
            }
            Vector3 local = ship.transform.InverseTransformPoint(at);
            float z = Mathf.Clamp(local.z, m.KeelMin, m.KeelMax);
            float floor = m.FloorAt(z);
            return local.z > m.SternTip && local.z < m.BowTip && local.y > floor - 0.6f && local.y < m.Top(z) + 4f
                && Mathf.Abs(local.x) < HullMath.WidthAt(m.Outline(z), Mathf.Clamp(local.y, floor, m.Top(z) - 0.01f)) + 0.1f;
        }

        // Calls the tame animals near the ramp that are not on the player's side of it, the nearest first.
        internal static int Call(ShipRamps ship, ShipRamps.Ramp ramp, Humanoid user) {
            BakedShip baked = ship.GetComponent<BakedShip>();
            bool aboard = Aboard(baked, user.transform.position);
            Vector3 middle = ship.transform.TransformPoint(ramp.Spot.Hinge);
            List<MonsterAI> animals = Character.GetAllCharacters()
                .Where(c => c.IsTamed() && c.IsDead() == false && Vector3.Distance(c.transform.position, middle) < CallReach && Hitched.Holds(c) == false && Aboard(baked, c.transform.position) != aboard)
                .OrderBy(c => Vector3.Distance(c.transform.position, middle)).Select(c => c.GetComponent<MonsterAI>()).Where(ai => ai != null).Take(MostCalled).ToList();
            for (int i = 0; i < animals.Count; i++) {
                animals[i].GetComponent<ZNetView>().ClaimOwnership();
                called[animals[i]] = (ship, ramp, aboard, (i % 2 == 0 ? -Apart : Apart) * (i / 2 + 1), Time.time + Patience);
            }
            return animals.Count;
        }

        // Walks an animal to `goal` by way of a ramp, or straight there once it is on the right side. False when the
        // game's own way there will do, true with `arrived` when it has got there.
        private static bool Walk(MonsterAI ai, ShipRamps ship, ShipRamps.Ramp ramp, bool toDeck, Vector3 goal, bool run, float dt, out bool arrived) {
            arrived = false;
            Vector3 at = ai.transform.position;
            bool aboard = Aboard(ship.GetComponent<BakedShip>(), at);
            (Vector3 footLocal, Vector3 headLocal) = ShipRamps.Path(ramp);
            Vector3 foot = ship.transform.TransformPoint(footLocal), head = ship.transform.TransformPoint(headLocal);
            Vector3 way = foot - head;
            way.y = 0f;
            float along = Vector3.Dot(at - head, way.normalized);
            float across = Mathf.Abs(Vector3.Dot(at - head, Vector3.Cross(Vector3.up, way.normalized)));
            bool onRamp = across < ramp.Spot.Width * 0.5f + 0.3f && along > 0.6f && along < way.magnitude + 0.8f;
            // Along the ramp's middle: off it, back to it first, so as not to catch on the posts beside the opening or be
            // walked off the edge.
            float ahead = across < ramp.Spot.Width * 0.5f - ai.m_character.GetRadius() - 0.2f ? 2f : 0.4f;
            if (toDeck) {
                if (onRamp) {
                    goal = along > 2.5f ? head + way.normalized * (along - ahead) : head - way.normalized;
                } else if (aboard == false) {
                    if (Level(at, foot)) {
                        return Straight(ai, foot, run);
                    }
                    ai.MoveTo(dt, foot, 0f, run);
                    return true;
                } else if (Utils.DistanceXZ(at, goal) < 1f) {
                    ai.StopMoving();
                    arrived = true;
                    return true;
                }
            } else if (aboard || onRamp) {
                goal = onRamp ? head + way.normalized * (along + ahead) : Utils.DistanceXZ(at, head) < 0.8f ? foot : head;
            } else {
                return false;
            }
            return Straight(ai, goal, run);
        }

        // Whether the way there is short and level with solid footing all along it, so that it needs no finding. The
        // game's own map of where to walk is slow to take in a new dock, and leads off its edge until it has.
        private static bool Level(Vector3 at, Vector3 to) => Vector3.Distance(at, to) < 6f
            && Enumerable.Range(1, 4).All(i => ZoneSystem.instance.GetSolidHeight(Vector3.Lerp(at, to, i / 4f), out float height, 1) && Mathf.Abs(height - to.y) < 0.8f);

        // Turning on the spot first, as the game's own wide turn would take it off the ramp's edge.
        private static bool Straight(MonsterAI ai, Vector3 goal, bool run) {
            Vector3 dir = goal - ai.transform.position;
            dir.y = 0f;
            if (ai.IsLookingTowards(dir, 35f)) {
                ai.MoveTowards(dir, run);
            } else {
                ai.StopMoving();
                ai.LookTowards(dir.normalized);
            }
            return true;
        }

        [HarmonyPatch(typeof(MonsterAI), nameof(MonsterAI.UpdateAI))]
        private static class CallPatch {
            private static bool Prefix(MonsterAI __instance, float dt, ref bool __result) {
                if (Hitched.Holds(__instance.m_character)) {
                    __result = true;
                    return false;
                }
                if (called.Count == 0 || called.TryGetValue(__instance, out (ShipRamps ship, ShipRamps.Ramp ramp, bool aboard, float along, float until) call) == false) {
                    return true;
                }
                if (call.ship != null && call.ramp.Open > 0.95f && Time.time < call.until && __instance.m_nview.IsOwner()) {
                    (Vector3 foot, Vector3 head) = ShipRamps.Path(call.ramp);
                    Vector3 goal = call.ship.transform.TransformPoint(call.aboard ? new Vector3(0f, head.y, head.z + call.along)
                        : foot + (foot - head).normalized * 1.5f + call.ramp.Spot.Along * call.along);
                    if (Walk(__instance, call.ship, call.ramp, call.aboard, goal, false, dt, out bool arrived) == false) {
                        Vector3 at = __instance.transform.position;
                        if (Utils.DistanceXZ(at, goal) < 0.5f) {
                            arrived = true;
                        } else if (Level(at, goal)) {
                            Straight(__instance, goal, false);
                        } else {
                            arrived = __instance.MoveTo(dt, goal, 1f, false);
                        }
                    }
                    if (arrived == false) {
                        __result = true;
                        return false;
                    }
                }
                foreach (MonsterAI gone in called.Keys.Where(a => a == null || a == __instance).ToList()) {
                    called.Remove(gone);
                }
                __instance.StopMoving();
                return true;
            }
        }

        // With nobody to follow, an animal aboard would wander over the side.
        [HarmonyPatch(typeof(BaseAI), nameof(BaseAI.IdleMovement))]
        private static class StayPatch {
            private static bool Prefix(BaseAI __instance) {
                if (BakedShip.Instances.Count == 0 || __instance.m_character.IsTamed() == false) {
                    return true;
                }
                Vector3 at = __instance.transform.position;
                foreach (BakedShip ship in BakedShip.Instances) {
                    if (Vector3.Distance(ship.transform.position, at) < ship.Header.Length && Aboard(ship, at)) {
                        __instance.StopMoving();
                        return false;
                    }
                }
                return true;
            }
        }

        // A follower aboard, on a ramp, or with its player aboard.
        [HarmonyPatch(typeof(BaseAI), nameof(BaseAI.Follow))]
        private static class FollowPatch {
            private static bool Prefix(BaseAI __instance, GameObject go, float dt) {
                if (BakedShip.Instances.Count == 0 || !(__instance is MonsterAI ai) || ai.m_character.IsFlying()) {
                    return true;
                }
                Vector3 at = ai.transform.position, player = go.transform.position;
                foreach (BakedShip ship in BakedShip.Instances) {
                    if (ship.Model == null || Vector3.Distance(ship.transform.position, at) > ship.Header.Length * 0.5f + 25f) {
                        continue;
                    }
                    bool toDeck = Aboard(ship, player);
                    float distance = Vector3.Distance(at, player);
                    if (toDeck && Aboard(ship, at)) {
                        if (distance < 3f) {
                            ai.StopMoving();
                        } else {
                            Straight(ai, player, distance > 10f);
                        }
                        return false;
                    }
                    ShipRamps ramps = ship.Docking;
                    ShipRamps.Ramp ramp = ramps.Ramps.Where(r => r.Open > 0.95f).OrderBy(r => (ship.transform.TransformPoint(r.Spot.Hinge) - at).sqrMagnitude).FirstOrDefault();
                    if (ramp != null && Walk(ai, ramps, ramp, toDeck, player, distance > 10f, dt, out _)) {
                        return false;
                    }
                }
                return true;
            }
        }
    }
}
