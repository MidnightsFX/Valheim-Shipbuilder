using Shipbuilder.modules.Blueprints;
using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using Shipbuilder.modules.Ships;
using Shipbuilder.modules.Slipways;
using Shipbuilder.modules.Transactions;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using ValheimAutoTest;

namespace ShipbuilderAutoTest {

    // Single-player run: build a Meadows ship on a slipway at a shore, launch it, sail it, haul it out.
    internal static class ShipSteps {
        internal const int TestBuildPieces = 66;

        // What the tests load into the reference ship's two barrels: the first three into one, the rest into the
        // other. Each is a stack or more of 50 at most, seven stacks in all.
        internal static readonly (string item, int amount)[] TestCargo = { ("Wood", 150), ("Stone", 30), ("Resin", 20), ("Flint", 20), ("LeatherScraps", 10) };
        // Put into the hold of the launched ship through one of its barrels.
        internal const int FlintAddedAtSea = 10;

        internal static Slipway slipway;
        private static BakedShip ship;
        private static long playerId;
        // The test build plus whatever the placement step adds through the hammer.
        private static int expectedPieces = TestBuildPieces;

        internal static IEnumerator Geometry() {
            Check(XxHash64.Hash(new byte[0]) == unchecked((long)0xEF46DB3751D8E999UL), "xxHash64 of nothing");
            Check(XxHash64.Hash(Encoding.ASCII.GetBytes("abc")) == unchecked((long)0x44BC2CF5AD770999UL), "xxHash64 of abc");
            Check(XxHash64.Hash(Encoding.ASCII.GetBytes("Nobody inspects the spammish repetition")) == unchecked((long)0xFBCEA83C8A378BF1UL), "xxHash64 of a long text");

            ShipModel model = new ShipModel(ReferenceShip());
            ShipStats stats = ShipStats.Compute(model, 300);
            AutoTest.Log($"reference ship: length {stats.Length:0.00} beam {stats.Beam:0.00} health {stats.MaxHealth:0} weight {stats.Weight:0} capacity {stats.Capacity:0} draft {stats.Draft:0.000} sail {stats.SailArea:0.0} problems [{string.Join(", ", stats.Problems)}]");
            Check(stats.CanLaunch, "the reference ship can be launched");
            Check(model.Parts.Count == TestBuildPieces, $"sb-test-build lays {model.Parts.Count} Meadows pieces");
            Check(stats.Length > 7f && stats.Length <= 8f, $"reference ship is {stats.Length:0.00} m long");
            Check(Mathf.Abs(stats.Beam - 3f) < 0.05f, $"reference ship is {stats.Beam:0.00} m wide");
            Check(stats.Draft > 0.05f && stats.Draft < stats.Depth * 0.6f, $"reference ship floats {stats.Draft:0.000} m deep");

            Blueprint bp = Blueprint.From(model);
            Blueprint read = Blueprint.Read(bp.Bytes);
            Check(read != null && read.Hash == bp.Hash, "a blueprint reads back with the same hash");
            Check(read != null && read.ToModel().Parts.Count == model.Parts.Count, "a blueprint keeps every piece");
            Blueprint shuffled = Blueprint.From(new ShipModel(ReferenceShip().AsEnumerable().Reverse()));
            Check(shuffled.Hash == bp.Hash, "a blueprint does not depend on the order of its pieces");
            AutoTest.Log($"blueprint {bp.Hash:x16}: {bp.Bytes.Length} bytes for {bp.Parts.Count} pieces");

            Check(ShipStats.Compute(new ShipModel(ReferenceShip().Where(p => p.Def.Role != PartRole.Helm)), 300).Problems.Any(p => p.StartsWith("$sb_problem_helm")), "a ship without a helm cannot launch");
            Check(ShipStats.Compute(new ShipModel(ReferenceShip().Where(p => !(p.Def.Role == PartRole.Hull && Mathf.Abs(p.Z) < 0.01f))), 300).Problems.Any(p => p.StartsWith("$sb_problem_hullgap")), "a hull with a gap cannot launch");
            Strakes(model);

            List<PartRecord> barrels = model.Of(PartRole.Barrel).ToList();
            Check(barrels.Count == 2 && Mathf.Abs(barrels[0].X + barrels[1].X) < 0.01f && Mathf.Abs(barrels[0].X) > 0.3f, $"the reference ship has a barrel on each side of its deck ({string.Join(", ", barrels.Select(b => $"{b.X:0.00},{b.Z:0.00}"))})");
            Check(stats.BarrelSlots == 16 && stats.HoldSlots == 16, $"two Meadows barrels make a hold of 16 slots ({stats.BarrelSlots} in barrels, {stats.HoldSlots} in the hold)");
            Check(ShipStats.Rows(0, 48) == 0 && ShipStats.Rows(8, 48) == 1 && ShipStats.Rows(10, 48) == 2 && ShipStats.Rows(80, 48) == 6, "the hold is 8 slots wide, rounds up and stops at the cap");
            float barrelZ = barrels[0].Z;
            Check(ShipStats.Compute(new ShipModel(ReferenceShip().Where(p => !(p.Def.Role == PartRole.Deck && barrelZ >= p.ZMin - 0.01f && barrelZ <= p.ZMax + 0.01f))), 300).Problems.Any(p => p.StartsWith("$sb_problem_barreldeck")), "a barrel with no deck under it cannot launch");
            List<float> sides = read?.ToModel().Of(PartRole.Barrel).Select(b => b.X).OrderBy(x => x).ToList() ?? new List<float>();
            Check(sides.SequenceEqual(barrels.Select(b => b.X).OrderBy(x => x)), "a blueprint keeps where each barrel stands across the deck");

            // A hold of 16 full stacks emptied into a barrel of 10 slots: whole stacks move, and what does not fit stays.
            Inventory hold = new Inventory("hold", null, 8, 2);
            hold.AddItem("Wood", 800, 1, 0, 0L, "", false);
            Inventory barrel = new Inventory("barrel", null, 5, 2);
            ShipCargo.Move(hold, new[] { barrel });
            Check(hold.NrOfItems() == 6 && barrel.NrOfItems() == 10 && barrel.CountItems("$item_wood") == 500 && hold.CountItems("$item_wood") == 300, $"cargo moves stack by stack ({barrel.NrOfItems()} stacks moved, {hold.NrOfItems()} left)");
            yield break;
        }

        internal static Dictionary<string, int> Expected(bool withFlintAddedAtSea) {
            Dictionary<string, int> totals = TestCargo.ToDictionary(c => c.item, c => c.amount);
            if (withFlintAddedAtSea) {
                totals["Flint"] += FlintAddedAtSea;
            }
            return totals;
        }

        internal static Dictionary<string, int> Totals(IEnumerable<Inventory> inventories) {
            Dictionary<string, int> totals = new Dictionary<string, int>();
            foreach (ItemDrop.ItemData item in inventories.SelectMany(i => i.GetAllItems())) {
                string name = item.m_dropPrefab != null ? item.m_dropPrefab.name : item.m_shared.m_name;
                totals.TryGetValue(name, out int sum);
                totals[name] = sum + item.m_stack;
            }
            return totals;
        }

        internal static bool Same(Dictionary<string, int> a, Dictionary<string, int> b) => a.Count == b.Count && a.All(e => b.TryGetValue(e.Key, out int n) && n == e.Value);

        internal static string Show(Dictionary<string, int> totals) => string.Join(", ", totals.OrderBy(t => t.Key).Select(t => $"{t.Value} {t.Key}"));

        internal static List<Container> Barrels(Slipway on) {
            return on.Parts.Where(p => p != null && p.Def.OnDeck).OrderBy(p => on.LocalZ(p.transform.position)).ThenBy(p => on.LocalX(p.transform.position))
                .Select(p => p.GetComponent<Container>()).ToList();
        }

        internal static Container Hold(BakedShip ship) => ship.transform.Find(ShipPrefab.HoldPath)?.GetComponent<Container>();

        internal static void FillBarrels(Slipway on) {
            List<Container> barrels = Barrels(on);
            for (int i = 0; i < TestCargo.Length; i++) {
                barrels[i < 3 ? 0 : barrels.Count - 1].GetInventory().AddItem(TestCargo[i].item, TestCargo[i].amount, 1, 0, 0L, "", false);
            }
            AutoTest.Log($"barrels hold {Show(Totals(barrels.Select(b => b.GetInventory())))}");
        }

        // Opens the launched ship's hold through the barrel nearest the player, as the use key on it does.
        internal static IEnumerator OpenHold(BakedShip ship) {
            Player player = Player.m_localPlayer;
            HoldProxy barrel = ship.GetComponentsInChildren<HoldProxy>().OrderBy(b => Vector3.Distance(b.transform.position, player.transform.position)).FirstOrDefault();
            if (barrel == null) {
                AutoTest.Fail("the ship has no barrels to open its hold from");
                yield break;
            }
            barrel.Interact(player, false, false);
            float until = Time.time + 10f;
            while (InventoryGui.instance.IsContainerOpen() == false && Time.time < until) {
                yield return new WaitForSeconds(0.25f);
            }
            yield return new WaitForSeconds(1f);
            Check(InventoryGui.instance.IsContainerOpen() && Hold(ship).IsInUse(), "a barrel opens the ship's hold");
            Check(Vector3.Distance(Hold(ship).transform.position, barrel.transform.position) < 0.01f, "the hold opens where the barrel stands, so the window stays open");
        }

        internal static List<PartRecord> ReferenceShip() => Records(0, 14f);

        internal static List<PartRecord> Records(int level, float slipwayLength) {
            return Shipbuilder.modules.Parts.ReferenceShip.Plan(level, slipwayLength)
                .Select(p => new PartRecord { Def = p.def, Shape = p.def.Shape, X = p.x, Z = p.z, Creator = 42L })
                .ToList();
        }

        internal static void Check(bool ok, string what) {
            if (ok) {
                AutoTest.Log($"ok: {what}");
            } else {
                AutoTest.Fail(what);
            }
        }

        // A spot where land meets water deep enough from `from` to `to` metres out and `halfWidth` to each side:
        // the slipway stands on the land with its middle at the shore.
        internal static bool FindShore(Vector3 around, float from, float to, float halfWidth, float depth, Vector3? avoid, out Vector3 at, out Vector3 dir) {
            WorldGenerator gen = WorldGenerator.instance;
            float water = ZoneSystem.instance.m_waterLevel;
            for (float r = 40f; r < 3000f; r += 20f) {
                for (float a = 0f; a < 360f; a += 8f) {
                    Vector3 p = around + Quaternion.Euler(0f, a, 0f) * Vector3.forward * r;
                    float h = gen.GetHeight(p.x, p.z);
                    if (h < water + 0.6f || h > water + 2.5f || (avoid.HasValue && Vector3.Distance(Flat(p), Flat(avoid.Value)) < 80f)) {
                        continue;
                    }
                    for (float d = 0f; d < 360f; d += 30f) {
                        Vector3 f = Quaternion.Euler(0f, d, 0f) * Vector3.forward;
                        Vector3 side = new Vector3(f.z, 0f, -f.x);
                        bool deep = true;
                        for (float s = from; s <= to && deep; s += 2f) {
                            for (float x = -halfWidth; x <= halfWidth && deep; x += Mathf.Max(1f, halfWidth)) {
                                Vector3 q = p + f * s + side * x;
                                deep = gen.GetHeight(q.x, q.z) < water - depth;
                            }
                        }
                        float back = gen.GetHeight(p.x - f.x * 7f, p.z - f.z * 7f);
                        if (deep && back > water + 0.3f && back < h + 3f) {
                            at = new Vector3(p.x, h, p.z);
                            dir = f;
                            return true;
                        }
                    }
                }
            }
            at = around;
            dir = Vector3.forward;
            return false;
        }

        internal static IEnumerator MoveTo(Vector3 position, Vector3 lookAt, bool distant) {
            Player player = Player.m_localPlayer;
            if (distant) {
                player.TeleportTo(position, Quaternion.LookRotation(Flat(lookAt - position)), true);
                float until = Time.time + 90f;
                while ((player.IsTeleporting() || ZNetScene.instance.IsAreaReady(position) == false) && Time.time < until) {
                    yield return new WaitForSeconds(0.5f);
                }
                yield return new WaitForSeconds(2f);
            }
            if (ZoneSystem.instance.GetGroundHeight(position, out float ground)) {
                position.y = Mathf.Max(position.y, ground + 0.1f);
            }
            player.transform.position = position;
            Body(player).position = position;
            Body(player).linearVelocity = Vector3.zero;
            yield return new WaitForSeconds(0.3f);
            Look(lookAt);
            yield return new WaitForSeconds(0.5f);
            Look(lookAt);
        }

        // The camera follows the player's look yaw and pitch, not SetLookDir.
        internal static void Look(Vector3 at) {
            Player player = Player.m_localPlayer;
            Vector3 dir = at - player.m_eye.position;
            player.transform.rotation = Quaternion.LookRotation(Flat(dir));
            player.SetMouseLookForward(true);
            float pitch = Mathf.Atan2(-dir.y, Flat(dir).magnitude) * Mathf.Rad2Deg;
            player.SetMouseLook(new Vector2(0f, -pitch));
        }

        // Trees and rocks around the slipway would hide it from the camera.
        internal static void ClearAround(Vector3 center, float radius) {
            int removed = 0;
            foreach (ZNetView nview in Object.FindObjectsByType<ZNetView>(FindObjectsSortMode.None)) {
                if (nview == null || nview.IsValid() == false || Vector3.Distance(Flat(nview.transform.position), Flat(center)) > radius) {
                    continue;
                }
                GameObject go = nview.gameObject;
                if (go.GetComponent<TreeBase>() || go.GetComponent<TreeLog>() || go.GetComponent<MineRock>() || go.GetComponent<MineRock5>()
                    || go.GetComponent<Destructible>() || go.GetComponent<Pickable>()) {
                    nview.ClaimOwnership();
                    ZNetScene.instance.Destroy(go);
                    removed++;
                }
            }
            AutoTest.Log($"cleared {removed} trees and rocks");
        }

        // The test world is kept between runs, so a shore may still hold an earlier run's slipway, ship or crates.
        internal static void ClearShipbuilder(Vector3 center, float radius) {
            int removed = 0;
            foreach (ZNetView nview in Object.FindObjectsByType<ZNetView>(FindObjectsSortMode.None)) {
                if (nview == null || nview.IsValid() == false || Vector3.Distance(Flat(nview.transform.position), Flat(center)) > radius) {
                    continue;
                }
                GameObject go = nview.gameObject;
                if (go.GetComponent<Slipway>() || go.GetComponent<ShipPart>() || go.GetComponent<BakedShip>() || Utils.GetPrefabName(go) == "CargoCrate") {
                    nview.ClaimOwnership();
                    ZNetScene.instance.Destroy(go);
                    removed++;
                }
            }
            AutoTest.Log($"cleared {removed} objects left by earlier runs");
        }

        internal static T Private<T>(object target, string field) {
            return (T)target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(target);
        }

        // Character.m_body is protected, and the runtime enforces that for fields even against publicized references.
        internal static Rigidbody Body(Player player) => player.GetComponent<Rigidbody>();

        internal static IEnumerator Arrive(Vector3 position, Vector3 lookAt) => MoveTo(position, lookAt, true);

        // On the shore beside the slipway, clear of the ship, looking out over the launch spot.
        internal static IEnumerator StandBeside() => MoveTo(slipway.transform.TransformPoint(-7f, 2f, 2f), slipway.transform.TransformPoint(0f, 0f, 14f), false);

        internal static IEnumerator StandOn(Vector3 position) {
            Player player = Player.m_localPlayer;
            player.transform.position = position;
            Body(player).position = position;
            Body(player).linearVelocity = Vector3.zero;
            yield return new WaitForSeconds(2f);
        }

        // A ship sailing straight into the wind gets almost no push from its sail, as in vanilla, so the sailing
        // checks set the wind behind the ship rather than depend on the weather.
        internal static void TailWind(BakedShip ship) => EnvMan.instance.SetDebugWind(ship.transform.eulerAngles.y, 0.6f);

        internal static IEnumerator TakeHelm(BakedShip ship) {
            Player player = Player.m_localPlayer;
            Ship vanilla = ship.GetComponent<Ship>();
            yield return StandOn(ship.transform.TransformPoint(0f, ship.Header.DeckCenter.y + 0.6f, 0.5f));
            Check(player.GetStandingOnShip() == vanilla, "the player stands on the ship's deck");
            Check(vanilla.IsPlayerInBoat(player), "the ship counts the player as aboard");

            ShipControlls helm = ship.GetComponentInChildren<ShipControlls>();
            player.transform.position = helm.transform.position + Vector3.up * 0.4f + ship.transform.forward * 0.6f;
            Body(player).position = player.transform.position;
            yield return new WaitForSeconds(1f);
            helm.Interact(player, false, false);
            yield return new WaitForSeconds(1.5f);
            Check(player.IsAttachedToShip(), "the player took the helm");
        }

        // Brings the stopped ship (owned here) to the slipway's water end, steps ashore and hauls it out.
        internal static IEnumerator DockAndHaulOut() {
            BakedShip ship = BakedShip.Instances.FirstOrDefault();
            if (ship == null) {
                AutoTest.Fail("no ship to haul out");
                yield break;
            }
            ship.GetComponent<Ship>().Stop();
            Player.m_localPlayer.AttachStop();
            yield return StandBeside();
            yield return new WaitForSeconds(2f);
            Rigidbody body = ship.GetComponent<Rigidbody>();
            Vector3 dock = ShipTransactions.LaunchPoint(slipway.transform.position, slipway.transform.rotation, slipway, ship.Header.Length, ship.Header.Draft);
            dock.y = ship.transform.position.y;
            body.position = dock;
            body.rotation = slipway.transform.rotation;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            yield return new WaitForSeconds(4f);

            AutoTest.RunCommand("sb-haulout");
            float until = Time.time + 15f;
            while ((BakedShip.Instances.Count > 0 || slipway.Parts.Count < expectedPieces) && Time.time < until) {
                yield return new WaitForSeconds(0.25f);
            }
            yield return new WaitForSeconds(1f);
        }

        internal static Vector3 Flat(Vector3 v) {
            v.y = 0f;
            return v.sqrMagnitude < 1e-4f ? Vector3.forward : v;
        }

        internal static IEnumerator PlaceSlipway() {
            Player player = Player.m_localPlayer;
            playerId = player.GetPlayerID();
            if (FindShore(player.transform.position, 8f, 26f, 2f, 1.5f, null, out Vector3 at, out Vector3 dir) == false) {
                AutoTest.Fail("no shore with deep water found near the spawn");
                yield break;
            }
            AutoTest.Log($"shore at {at:F1}, sea towards {dir:F2}");
            yield return MoveTo(at - dir * 9f + Vector3.up * 2f, at, true);
            AutoTest.RunCommand("tod 0.45");
            ClearAround(at + dir * 4f, 26f);
            ClearShipbuilder(at, 60f);
            yield return new WaitForSeconds(1f);
            if (ZoneSystem.instance.GetGroundHeight(at, out float ground)) {
                at.y = ground;
            }
            GameObject prefab = ZNetScene.instance.GetPrefab(Slipway.PrefabName);
            if (prefab == null) {
                AutoTest.Fail("the slipway prefab is missing");
                yield break;
            }
            GameObject placed = Object.Instantiate(prefab, at, Quaternion.LookRotation(dir));
            placed.GetComponent<Piece>().SetCreator(playerId, Splatform.PlatformManager.DistributionPlatform.LocalUser.PlatformUserID);
            yield return new WaitForSeconds(1f);
            slipway = placed.GetComponent<Slipway>();
            Check(slipway != null && Slipway.Instances.Contains(slipway), "the slipway is placed and registered");
            float depth = ZoneSystem.instance.m_waterLevel - ZoneSystem.instance.GetGroundHeight(at + dir * 16f);
            AutoTest.Log($"water {depth:0.0} m deep at the launch spot");
            yield return MoveTo(slipway.transform.TransformPoint(-7f, 2f, -8f), slipway.transform.TransformPoint(0f, 1f, 0f), false);
            yield return StudySteps.CameraShot(slipway.transform.TransformPoint(-8f, 4.5f, -9f), slipway.transform.TransformPoint(0f, 0.3f, 2f), "slipway");
            yield return StudySteps.CameraShot(slipway.transform.TransformPoint(-6f, 2.5f, slipway.Length * 0.5f + 6f), slipway.transform.TransformPoint(0f, 0f, slipway.Length * 0.5f - 2f), "slipway water end");
        }

        internal static IEnumerator Build() {
            if (slipway == null) {
                AutoTest.Fail("no slipway");
                yield break;
            }
            AutoTest.RunCommand("sb-test-build");
            yield return new WaitForSeconds(2f);
            Check(slipway.Parts.Count == TestBuildPieces, $"{slipway.Parts.Count} pieces registered on the slipway");
            Piece keel = ZNetScene.instance.GetPrefab("SB_Keel_Meadows").GetComponent<Piece>();
            Check(keel.m_craftingStation != null && keel.m_craftingStation.m_name == "$sb_slipway", $"ship pieces need the slipway as their station ({keel.m_craftingStation?.m_name})");
            Check(CraftingStation.HaveBuildStationInRange("$sb_slipway", slipway.transform.position) != null, "the slipway works as a crafting station");
            Check(keel.m_resources.Any(r => r.m_resItem?.name == "Wood") && keel.m_resources.Any(r => r.m_resItem?.name == "Resin"), "a Meadows keel costs wood and resin");
            ShipStats stats = slipway.Stats;
            Check(stats != null && stats.CanLaunch, $"the built ship can launch ({string.Join(", ", stats?.Problems ?? new List<string>())})");
            AutoTest.RunCommand("sb-stats");
            Check(slipway.Parts.All(p => p.Creator == playerId), "every piece knows its builder");

            float? rib = PlacementPatch.Snap(slipway, PartCatalog.Get("SB_Rib_Meadows_Narrow"), 0.3f, out string why);
            Check(rib.HasValue && Mathf.Abs(rib.Value - 0.25f) < 0.01f, $"a rib aimed at 0.3 snaps to the free joint at 0.25 (got {rib})");
            Check(PlacementPatch.Snap(slipway, PartCatalog.Get("SB_Bow_Meadows"), 3f, out why) == null && why == "$sb_msg_onlyone", "a second bow is refused");
            Check(PlacementPatch.Snap(slipway, PartCatalog.Get("SB_Hull_Meadows"), 0f, out why) == null && why == "$sb_msg_noroom", "a hull piece with no free span is refused");
            Check(PlacementPatch.Snap(slipway, PartCatalog.Get("SB_Keel_Meadows"), 6f, out why) is float k && Mathf.Abs(k - 3f) < 0.01f, "a keel piece extends the keel at its end");
            string hover = slipway.GetHoverText();
            AutoTest.Log($"hover: {hover.Replace('\n', '|')}");
            Check(hover.Contains("Launch"), "the slipway offers to launch");
            Check(hover.Contains(Localization.instance.Localize("$sb_stat_hold 16")), "the slipway shows the hold the barrels make");

            List<Container> barrels = Barrels(slipway);
            Check(barrels.Count == 2 && barrels.All(b => b != null && b.GetInventory().GetWidth() == 4 && b.GetInventory().GetHeight() == 2), "the ship has two Meadows barrels of 4 by 2 slots");
            PartDef barrelDef = PartCatalog.Get("SB_Barrel_Meadows");
            PartRecord placed = slipway.Current.Of(PartRole.Barrel).First();
            BoxCollider box = barrels[0].GetComponentInChildren<BoxCollider>();
            float bottom = slipway.transform.InverseTransformPoint(box.bounds.center).y - box.size.y * 0.5f;
            float deck = slipway.KeelTop + slipway.Current.FloorAt(placed.Z);
            Check(Mathf.Abs(bottom - deck) < 0.05f, $"a barrel stands on the deck (bottom {bottom:0.00}, deck {deck:0.00})");
            Check(barrels[0].GetComponent<ShipPart>().GetHoverText().Contains(Localization.instance.Localize("$sb_piece_barrel")), "a barrel on the slipway opens as a chest");
            Check(PlacementPatch.SnapOnDeck(slipway, barrelDef, placed.X, placed.Z + 0.25f, out string barrelWhy) == null && barrelWhy == "$sb_msg_noroom", "a barrel cannot stand on another");
            Check(PlacementPatch.SnapOnDeck(slipway, barrelDef, 0f, slipway.Current.KeelMax + 1f, out barrelWhy) == null && barrelWhy == "$sb_msg_needdeck", "a barrel needs a deck under it");
            Check(PlacementPatch.SnapOnDeck(slipway, barrelDef, 5f, 2f, out _) is Vector2 edge && edge.x < slipway.Current.FloorHalfWidth(2f), "a barrel aimed past the side stays on the deck");

            yield return MoveTo(slipway.transform.TransformPoint(-6f, 2.5f, -6f), slipway.transform.TransformPoint(0f, 1.5f, 0f), false);
            AutoTest.Shot("built");
            yield return MoveTo(slipway.transform.TransformPoint(5f, 3f, 7f), slipway.transform.TransformPoint(0f, 1.2f, -1f), false);
            AutoTest.Shot("built bow");
        }

        // A real placement through the hammer: the preview snaps to a free keel joint and places a rib there.
        internal static IEnumerator Placement() {
            if (slipway == null) {
                AutoTest.Fail("no slipway");
                yield break;
            }
            Player player = Player.m_localPlayer;
            // The game refuses to equip anything while swimming, and the last screenshot was taken from the water.
            yield return StandBeside();
            AutoTest.RunCommand("nocost");
            ItemDrop.ItemData hammer = player.GetInventory().AddItem("Hammer", 1, 1, 0, 0L, "", false);
            // A player still swimming when put ashore has the hammer put away again, so it is taken up until the
            // game is in build mode.
            for (int i = 0; i < 20 && player.InPlaceMode() == false; i++) {
                if (player.IsItemEquiped(hammer) == false) {
                    player.EquipItem(hammer);
                }
                yield return new WaitForSeconds(0.5f);
            }
            if (player.InPlaceMode() == false) {
                AutoTest.Fail($"the hammer does not put the player in build mode (at {slipway.transform.InverseTransformPoint(player.transform.position)} on the slipway, swimming {player.IsSwimming()}, on ground {player.IsOnGround()}, right hand {player.GetRightItem()?.m_shared.m_name}, station {player.GetCurrentCraftingStation()?.name}, inventory open {InventoryGui.IsVisible()})");
                yield break;
            }
            Piece rib = ZNetScene.instance.GetPrefab("SB_Rib_Meadows_Narrow").GetComponent<Piece>();
            Check(player.SetSelectedPiece(rib), "the hammer offers the narrow Meadows rib");
            yield return MoveTo(slipway.transform.TransformPoint(-4.5f, 1.6f, 0.3f), slipway.Anchor(0.3f) + Vector3.up * 0.3f, false);
            yield return new WaitForSeconds(1f);
            GameObject ghost = Private<GameObject>(player, "m_placementGhost");
            float ghostZ = ghost != null ? slipway.LocalZ(ghost.transform.position) : float.NaN;
            AutoTest.Log($"preview at z {ghostZ:0.000}, status {Private<Player.PlacementStatus>(player, "m_placementStatus")}");
            // The camera sits behind the player, so the aim lands on one of the two free joints either side of 0.3.
            bool onFreeJoint = slipway.Current.Keels.Any(k => Mathf.Abs(k.ZMax - ghostZ) < 0.01f) && slipway.Current.Ribs.All(r => Mathf.Abs(r.Z - ghostZ) > 0.01f);
            Check(ghost != null && ghost.activeSelf && onFreeJoint && Mathf.Abs(ghostZ - 0.3f) < 0.6f, $"the preview snaps to a free joint next to the aim (at {ghostZ:0.000})");
            AutoTest.Shot("preview");
            int before = slipway.Parts.Count;
            Check(player.TryPlacePiece(rib), "the rib is placed");
            yield return new WaitForSeconds(1f);
            Check(slipway.Parts.Count == before + 1, $"{slipway.Parts.Count - before} piece added to the ship");
            Check(slipway.Current.Ribs.Any(r => Mathf.Abs(r.Z - ghostZ) < 0.01f), "the rib stands where the preview showed it");
            expectedPieces = slipway.Parts.Count;

            yield return PlaceStrake(player);
            yield return PlaceBarrel(player);
            yield return RefuseMast(player);

            player.SetSelectedPiece(ZNetScene.instance.GetPrefab("piece_chest_wood").GetComponent<Piece>());
            yield return MoveTo(slipway.transform.TransformPoint(-4.5f, 1.6f, -1f), slipway.transform.TransformPoint(-1.5f, 0f, -1f), false);
            yield return new WaitForSeconds(1f);
            if (Private<GameObject>(player, "m_placementGhost") != null && Private<GameObject>(player, "m_placementGhost").activeSelf && slipway.Contains(Private<GameObject>(player, "m_placementGhost").transform.position)) {
                Check(Private<Player.PlacementStatus>(player, "m_placementStatus") != Player.PlacementStatus.Valid, "a chest cannot be built inside the slipway");
            }
            player.UnequipItem(hammer);
            yield return new WaitForSeconds(0.5f);
        }

        // The Meadows ship already has the one mast its length takes: the preview of another is refused, and says
        // why.
        private static IEnumerator RefuseMast(Player player) {
            Piece mast = ZNetScene.instance.GetPrefab("SB_Mast_Meadows").GetComponent<Piece>();
            Check(player.SetSelectedPiece(mast), "the hammer offers the Meadows mast");
            yield return MoveTo(slipway.transform.TransformPoint(-4.5f, 1.6f, -1.5f), slipway.Anchor(-1.5f) + Vector3.up * 0.3f, false);
            yield return new WaitForSeconds(1f);
            Player.PlacementStatus status = Private<Player.PlacementStatus>(player, "m_placementStatus");
            float? at = PlacementPatch.Snap(slipway, PartCatalog.Get("SB_Mast_Meadows"), -1.5f, out string why);
            AutoTest.Log($"second mast: status {status}, reason '{Localization.instance.Localize(why ?? "")}'");
            int before = slipway.Parts.Count;
            Check(at == null && why != null && why.StartsWith("$sb_msg_mastroom") && status == Player.PlacementStatus.Invalid,
                "a second mast is refused on a ship too short for it, saying how much length a mast needs");
            Check(player.TryPlacePiece(mast) == false && slipway.Parts.Count == before, "the refused mast is not placed");
        }

        // With one strake taken off, the hammer's preview finds that span and puts a strake back there.
        private static IEnumerator PlaceStrake(Player player) {
            PartRecord taken = slipway.Current.Strakes.FirstOrDefault(p => Mathf.Abs(p.Z - 1f) < 0.01f);
            ZNetView nview = (taken?.Owner as ShipPart)?.GetComponent<ZNetView>();
            if (nview == null) {
                AutoTest.Fail("no strake at 1 m to take off");
                yield break;
            }
            int before = slipway.Parts.Count;
            nview.ClaimOwnership();
            ZNetScene.instance.Destroy(nview.gameObject);
            yield return new WaitForSeconds(1f);
            Check(slipway.Parts.Count == before - 1 && slipway.Stats.Problems.Any(p => p.StartsWith("$sb_problem_strakegap")), "with a strake taken off the ship cannot launch");

            Piece strake = ZNetScene.instance.GetPrefab("SB_Strake_Meadows").GetComponent<Piece>();
            Check(player.SetSelectedPiece(strake), "the hammer offers the Meadows strake");
            yield return MoveTo(slipway.transform.TransformPoint(-4.5f, 1.6f, 1f), slipway.Anchor(1f) + slipway.transform.up * slipway.Current.Top(1f), false);
            yield return new WaitForSeconds(1f);
            GameObject ghost = Private<GameObject>(player, "m_placementGhost");
            float ghostZ = ghost != null ? slipway.LocalZ(ghost.transform.position) : float.NaN;
            Player.PlacementStatus status = Private<Player.PlacementStatus>(player, "m_placementStatus");
            AutoTest.Log($"strake preview at z {ghostZ:0.000}, status {status}");
            Check(ghost != null && ghost.activeSelf && Mathf.Abs(ghostZ - 1f) < 0.01f && status == Player.PlacementStatus.Valid, $"the strake preview fills the free span at 1 m (at {ghostZ:0.000})");
            AutoTest.Shot("strake preview");
            Check(player.TryPlacePiece(strake), "the strake is placed");
            yield return new WaitForSeconds(1f);
            Check(slipway.Parts.Count == before && slipway.Current.Strakes.Any(p => Mathf.Abs(p.Z - 1f) < 0.01f) && slipway.Stats.CanLaunch, "the strake is back and the ship can launch again");
        }

        // Through the hammer, looking down at the deck: the preview lands on a free spot there and the barrel joins
        // the ship. Away from the slipway the same barrel is an ordinary chest.
        private static IEnumerator PlaceBarrel(Player player) {
            Piece barrel = ZNetScene.instance.GetPrefab("SB_Barrel_Meadows").GetComponent<Piece>();
            Check(player.SetSelectedPiece(barrel), "the hammer offers the Meadows barrel");
            AutoTest.RunCommand("fly");
            Vector3 aim = slipway.Anchor(2f, 0.5f) + slipway.transform.up * slipway.Current.DeckAt(2f);
            yield return MoveTo(slipway.transform.TransformPoint(-3.5f, slipway.KeelTop + 2.5f, 2f), aim, false);
            yield return new WaitForSeconds(1f);
            GameObject ghost = Private<GameObject>(player, "m_placementGhost");
            Vector3 local = ghost != null ? slipway.transform.InverseTransformPoint(ghost.transform.position) : Vector3.zero;
            Player.PlacementStatus status = Private<Player.PlacementStatus>(player, "m_placementStatus");
            AutoTest.Log($"barrel preview at x {local.x:0.00} z {local.z:0.00}, status {status}");
            Check(ghost != null && ghost.activeSelf && Slipway.At(ghost.transform.position) == slipway && status == Player.PlacementStatus.Valid, "the barrel preview stands on the ship's deck");
            Check(Mathf.Abs(local.x - 0.5f) < 1f && Mathf.Abs(local.z - 2f) < 1f && Mathf.Abs(local.y - slipway.KeelTop) < 0.01f, "the barrel preview is near where the player looks");
            AutoTest.Shot("barrel preview");
            int before = slipway.Parts.Count;
            Check(player.TryPlacePiece(barrel), "the barrel is placed");
            yield return new WaitForSeconds(1f);
            Check(slipway.Parts.Count == before + 1 && slipway.Current.Of(PartRole.Barrel).Any(b => Mathf.Abs(b.X - local.x) < 0.01f && Mathf.Abs(b.Z - local.z) < 0.01f), "the barrel stands where the preview showed it");
            expectedPieces = slipway.Parts.Count;

            yield return MoveTo(slipway.transform.TransformPoint(0f, 3f, -16f), slipway.transform.TransformPoint(0f, 0f, -11f), false);
            yield return new WaitForSeconds(1f);
            ghost = Private<GameObject>(player, "m_placementGhost");
            status = Private<Player.PlacementStatus>(player, "m_placementStatus");
            AutoTest.Log($"barrel on land: preview {(ghost != null && ghost.activeSelf ? ghost.transform.position.ToString("F1") : "hidden")}, status {status}");
            Check(ghost != null && ghost.activeSelf && Slipway.At(ghost.transform.position) == null && status == Player.PlacementStatus.Valid, "a barrel can be built on land as a chest");
            AutoTest.RunCommand("fly");
            yield return StandBeside();
        }

        internal static IEnumerator Launch() {
            if (slipway == null) {
                AutoTest.Fail("no slipway");
                yield break;
            }
            FillBarrels(slipway);
            yield return MoveTo(slipway.transform.TransformPoint(-3f, 1.5f, slipway.Current.Of(PartRole.Barrel).First().Z), slipway.transform.TransformPoint(0f, slipway.KeelTop, 0f), false);
            Container open = Barrels(slipway).OrderBy(b => Vector3.Distance(b.transform.position, Player.m_localPlayer.transform.position)).First();
            open.GetComponent<ShipPart>().Interact(Player.m_localPlayer, false, false);
            yield return new WaitForSeconds(1.5f);
            Check(InventoryGui.instance.IsContainerOpen() && open.IsInUse(), "a barrel on the slipway opens");
            int refusals = AutoTest.FindLog("Launch refused: Someone has a barrel open").Count;
            AutoTest.RunCommand("sb-launch");
            yield return new WaitForSeconds(2f);
            Check(AutoTest.FindLog("Launch refused: Someone has a barrel open").Count > refusals && BakedShip.Instances.Count == 0, "launch is refused while a barrel is open");
            InventoryGui.instance.Hide();
            yield return new WaitForSeconds(2.5f);

            yield return StandBeside();
            yield return LaunchFrom(slipway);
            ship = BakedShip.Instances.FirstOrDefault();
            if (ship == null) {
                yield break;
            }
            AutoTest.Shot("launched");
            yield return MoveTo(ship.transform.position + slipway.transform.right * 9f + Vector3.up * 2f, ship.transform.position, false);
            AutoTest.Shot("launched side");
            float aft = ship.Model.KeelMin + 0.6f;
            yield return StandOn(ship.transform.TransformPoint(0f, ship.Model.FloorAt(aft) + 0.3f, aft));
            Look(ship.transform.TransformPoint(0f, ship.Model.FloorAt(ship.Model.Mid), ship.Model.KeelMax));
            yield return new WaitForSeconds(0.5f);
            AutoTest.Shot("launched deck");
        }

        // The barrels' cargo is in the ship's hold, which every barrel on deck opens.
        internal static IEnumerator Cargo() {
            if (ship == null) {
                AutoTest.Fail("no ship");
                yield break;
            }
            Container hold = Hold(ship);
            Dictionary<string, int> got = Totals(new[] { hold.GetInventory() });
            AutoTest.Log($"hold {hold.GetInventory().GetWidth()} x {hold.GetInventory().GetHeight()} holds {Show(got)}");
            Check(hold.GetInventory().GetWidth() == 8 && hold.GetInventory().GetHeight() == 3, "the hold has the 24 slots three Meadows barrels make");
            Check(Same(got, Expected(false)), "the barrels' cargo went into the hold");
            HoldProxy[] proxies = ship.GetComponentsInChildren<HoldProxy>();
            Check(proxies.Length == 3, $"the ship has a barrel to open the hold from for each barrel it was built with ({proxies.Length})");
            Check(proxies.All(p => p.GetHoverText().Contains(Localization.instance.Localize("$sb_hold"))), "the barrels on deck name the ship's hold");

            HoldProxy far = proxies.OrderBy(p => ship.transform.InverseTransformPoint(p.transform.position).z).Last();
            yield return StandOn(far.transform.position + ship.transform.right * (far.transform.localPosition.x > 0f ? -0.9f : 0.9f) + Vector3.up * 0.5f);
            yield return OpenHold(ship);
            hold.GetInventory().AddItem("Flint", FlintAddedAtSea, 1, 0, 0L, "", false);
            yield return new WaitForSeconds(0.5f);
            AutoTest.Shot("hold open");
            InventoryGui.instance.Hide();
            yield return new WaitForSeconds(1.5f);
            Check(hold.IsInUse() == false && ship.Nview.GetZDO().GetInt(ZDOVars.s_inUse) == 0, "the hold closes");
            Check(Same(Totals(new[] { ShipCargo.Read(ship.Nview.GetZDO(), "", 8, 3) }), Expected(true)), "what was put in the hold is saved with the ship");
            yield return StandBeside();
        }

        // Launches the build on the given slipway (the nearest one to the player), watches it slide into the water
        // and checks it floats as it should.
        internal static IEnumerator LaunchFrom(Slipway from) {
            AutoTest.RunCommand("sb-launch");
            float until = Time.time + 15f;
            while ((BakedShip.Instances.Count == 0 || from.Parts.Count > 0) && Time.time < until) {
                yield return null;
            }
            if (BakedShip.Instances.Count > 0) {
                yield return WatchSlide(from, BakedShip.Instances[0], from.Length > 20f ? "great slipway" : "slipway");
            }
            until = Time.time + 15f;
            while ((BakedShip.Instances.Count == 0 || BakedShip.Instances[0].Model == null) && Time.time < until) {
                yield return new WaitForSeconds(0.25f);
            }
            Check(BakedShip.Instances.Count == 1, $"{BakedShip.Instances.Count} ship launched");
            Check(from.Parts.Count == 0, $"{from.Parts.Count} pieces left on the slipway");
            BakedShip launched = BakedShip.Instances.FirstOrDefault();
            if (launched == null) {
                yield break;
            }
            Check(launched.Model != null, "the ship was built from its blueprint");
            foreach ((bool ok, string what) in Looks(launched)) {
                Check(ok, what);
            }
            Check(BlueprintStore.Count == 1, $"{BlueprintStore.Count} blueprint stored");
            AutoTest.Log($"ship colliders {launched.GetComponentsInChildren<BoxCollider>().Length}, meshes {launched.GetComponentsInChildren<MeshFilter>().Length}, health {launched.GetComponent<WearNTear>().m_health:0}, mass {launched.GetComponent<Rigidbody>().mass:0}");
            yield return new WaitForSeconds(6f);
            // Measured against the waves under the ship, averaged, because a rough sea lifts and drops it by metres.
            float off = 0f;
            for (int i = 0; i < 8; i++) {
                off += launched.transform.position.y - (Floating.GetLiquidLevel(launched.transform.position) - launched.Header.Draft);
                yield return new WaitForSeconds(0.5f);
            }
            off /= 8f;
            AutoTest.Log($"ship at y {launched.transform.position.y:0.00}, sea level {ZoneSystem.instance.m_waterLevel:0.00}, waves here {Floating.GetLiquidLevel(launched.transform.position):0.00}, draft {launched.Header.Draft:0.00}, up {launched.transform.up:F2}");
            Check(launched.transform.up.y > 0.94f, "the ship floats upright");
            Check(Mathf.Abs(off) < 0.8f, $"the ship floats at its waterline ({off:+0.00;-0.00} m off)");
        }

        // From beside the slipway's water end: the ship on the cradle, tipping onto the ramp, and in the water.
        private static IEnumerator WatchSlide(Slipway from, BakedShip launched, string label) {
            Vector3 local = from.transform.InverseTransformPoint(launched.transform.position);
            Check(launched.Sliding && Mathf.Abs(local.z) < from.Length * 0.5f && Mathf.Abs(local.y - from.KeelTop) < 0.3f,
                $"the ship starts to slide from where it was built ({local.z:0.0} m along the slipway, {local.y - from.KeelTop:+0.00;-0.00} m off the cradle)");
            float side = Mathf.Max(14f, launched.Header.Length * 0.9f);
            Vector3 eye = from.transform.TransformPoint(-side, side * 0.3f, from.Length * 0.5f - 2f);
            Vector3 look = from.transform.TransformPoint(0f, 0.5f, from.Length * 0.5f + 2f);
            GameCamera camera = GameCamera.instance;
            camera.enabled = false;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
            float edge = from.Length * 0.5f;
            float half = launched.Header.Length * 0.5f;
            float pitch = 0f, began = Time.time, until = Time.time + 40f;
            bool tipping = false, wet = false;
            AutoTest.Shot($"{label} slide start");
            while (launched != null && launched.Sliding && Time.time < until) {
                pitch = Mathf.Max(pitch, Mathf.Asin(Mathf.Clamp(-launched.transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg);
                if (tipping == false && from.transform.InverseTransformPoint(launched.transform.position).z > edge + half * 0.6f) {
                    tipping = true;
                    AutoTest.Shot($"{label} slide tipping");
                }
                // Against sea level, not the waves: a shallow hull's middle can ride above a passing trough.
                if (wet == false && launched.transform.position.y < ZoneSystem.instance.m_waterLevel) {
                    wet = true;
                    AutoTest.Shot($"{label} slide in the water");
                }
                yield return null;
            }
            camera.enabled = true;
            if (launched == null) {
                AutoTest.Fail("the ship was lost while it slid");
                yield break;
            }
            Vector3 afloat = ShipTransactions.LaunchPoint(from.transform.position, from.transform.rotation, from, launched.Header.Length, launched.Header.Draft);
            Vector3 off = launched.transform.position - afloat;
            AutoTest.Log($"{label} slide: {Time.time - began:0.0} s, tipped {pitch:0.0} degrees, ended {new Vector2(off.x, off.z).magnitude:0.00} m from its launch point and {off.y:+0.00;-0.00} m off its waterline");
            Check(launched.Sliding == false, "the slide ends");
            Check(tipping && wet && pitch > 1.5f && pitch < 10f, $"the ship tips onto the ramp as it slides off and goes into the water ({pitch:0.0} degrees)");
            Check(new Vector2(off.x, off.z).magnitude < 1.5f && Mathf.Abs(off.y) < 0.5f, "the ship comes to float at its launch point");
            Check(launched.GetComponent<Rigidbody>().isKinematic == false, "the water has the ship once it is in");
        }

        // Built on every machine that shows the ship: wood that does not flicker while the ship moves, and a water
        // mask across the hull's opening, above the deck and under the top edge, from end to end.
        internal static List<(bool ok, string what)> Looks(BakedShip launched) {
            List<(bool, string)> checks = new List<(bool, string)>();
            ShipModel model = launched.Model;
            if (model == null) {
                checks.Add((false, "the ship has no model to check its looks against"));
                return checks;
            }
            Material karveWood = ZNetScene.instance.GetPrefab("Karve").GetComponentsInChildren<MeshRenderer>(true)
                .Select(r => r.sharedMaterial).FirstOrDefault(m => m != null && m.name.StartsWith("smallboat"));
            List<Material> wood = launched.transform.Find("sb_visual").GetComponentsInChildren<MeshRenderer>()
                .Select(r => r.sharedMaterial).Where(m => m != null && m.HasProperty("_MoveableObject")).ToList();
            string[] floats = { "_MoveableObject", "_ValueNoise", "_ValueNoiseVertex", "_RippleDistance" };
            string[] keywords = { "_MOVEABLEOBJECT_ON", "_VALUENOISE_ON", "_VALUENOISEVERTEX_ON" };
            string Describe(Material m) => $"{m.name} " + string.Join(", ", floats.Select(f => $"{f} {m.GetFloat(f):0.###}")) + $", keywords [{string.Join(" ", m.shaderKeywords)}]";
            if (karveWood != null) {
                AutoTest.Log($"Karve wood: {Describe(karveWood)}");
            }
            foreach (Material m in wood) {
                AutoTest.Log($"ship wood: {Describe(m)}");
            }
            // IsKeywordEnabled says no for _MOVEABLEOBJECT_ON even on the Karve's own material, so the stored lists are compared.
            checks.Add((karveWood != null && wood.Count > 0 && wood.All(m => floats.All(f => m.GetFloat(f) == karveWood.GetFloat(f))
                && keywords.All(k => m.shaderKeywords.Contains(k) == karveWood.shaderKeywords.Contains(k))), $"the ship's {wood.Count} wood materials are set up for a moving object, as the Karve's is"));

            List<Transform> children = launched.transform.Cast<Transform>().ToList();
            List<Transform> sails = children.Where(c => c.name == "sb_sail").ToList();
            int braces = children.Count(c => c.name == "sb_brace");
            int expected = model.Of(PartRole.Sail).Count(s => model.MastAt(s.Z) != null);
            checks.Add((sails.Count == expected && braces == 2 * expected && sails.All(s => model.MastAt(s.localPosition.z) != null),
                $"each of the ship's {expected} sails turns on its own mast with a brace to either side ({sails.Count} sails, {braces} braces)"));

            MeshRenderer karve = ZNetScene.instance.GetPrefab("Karve").GetComponentsInChildren<MeshRenderer>(true)
                .FirstOrDefault(r => r.sharedMaterial != null && r.sharedMaterial.shader.name == "Custom/WaterMask");
            MeshRenderer mask = launched.transform.Find(BakedShip.MaskName)?.GetComponent<MeshRenderer>();
            checks.Add((mask != null && karve != null && mask.sharedMaterial == karve.sharedMaterial && mask.gameObject.layer == karve.gameObject.layer,
                "the ship has a water mask with the Karve's material and layer"));
            if (mask == null) {
                return checks;
            }
            Vector3[] vertices = mask.GetComponent<MeshFilter>().sharedMesh.vertices;
            List<Vector3> middle = vertices.Where(v => Mathf.Abs(v.z - model.Mid) < 0.3f).ToList();
            float y = middle.Count > 0 ? middle.Average(v => v.y) : float.NaN;
            float halfWidth = middle.Count > 0 ? middle.Max(v => Mathf.Abs(v.x)) : 0f;
            float deck = model.DeckAt(model.Mid);
            float top = model.Top(model.Mid);
            float from = vertices.Min(v => v.z);
            float to = vertices.Max(v => v.z);
            AutoTest.Log($"water mask: {vertices.Length} vertices, y {vertices.Min(v => v.y):0.00} to {vertices.Max(v => v.y):0.00}, z {from:0.0} to {to:0.0} (ship {model.SternTip:0.0} to {model.BowTip:0.0}), at the middle y {y:0.00} between deck {deck:0.00} and top {top:0.00}, half-width {halfWidth:0.00}");
            checks.Add((y > deck && y < top, "the water mask lies above the deck and under the top edge"));
            checks.Add((halfWidth >= model.FloorHalfWidth(model.Mid) - 0.05f, "the water mask spans the hull from side to side"));
            checks.Add((from < (model.SternTip + model.KeelMin) * 0.5f && to > (model.BowTip + model.KeelMax) * 0.5f, "the water mask reaches into the bow and stern"));
            return checks;
        }

        // The upper strake carries the side on up without a bend, the bow and stern rise with it, and once a ship
        // has strakes they must run its whole length, on hull planking.
        private static void Strakes(ShipModel model) {
            PartDef strake = PartCatalog.Get("SB_Strake_Meadows");
            float height = strake.Shape.StrakeHeight;
            Check(Mathf.Abs(model.Top(model.Mid) - model.Gunwale(model.Mid) - height) < 0.001f, $"an upper strake raises the side by its tier's {height} m");
            Vector2[] outline = model.Outline(model.Mid);
            int n = HullMath.SectionPoints;
            float bend = Vector2.Angle(outline[n] - outline[n - 1], outline[n - 1] - outline[n - 2]);
            Check(bend < 1f, $"the strake carries the side on without a bend ({bend:0.00} degrees)");
            Vector2[] bowStart = new Vector2[model.OutlinePoints];
            HullMath.EndSection(model, true, 0f, bowStart);
            Vector2[] keelEnd = model.Outline(model.KeelMax);
            Check(bowStart.Zip(keelEnd, (a, b) => (a - b).magnitude).Max() < 0.001f, "the bow starts with the outline of the hull and strake it closes");

            Check(ShipStats.Compute(new ShipModel(ReferenceShip().Where(p => !(p.Def.Role == PartRole.Strake && Mathf.Abs(p.Z) < 0.01f))), 300).Problems.Any(p => p.StartsWith("$sb_problem_strakegap")), "strakes with a gap cannot launch");
            ShipStats bare = ShipStats.Compute(new ShipModel(ReferenceShip().Where(p => p.Def.Role != PartRole.Strake)), 300);
            Check(bare.CanLaunch && Mathf.Abs(bare.Depth - (model.Top(model.Mid) - height)) < 0.001f, $"a ship without strakes can launch, its side {height} m lower ({string.Join(", ", bare.Problems)})");

            ShipModel open = new ShipModel(ReferenceShip().Where(p => !(p.Def.Role == PartRole.Strake && Mathf.Abs(p.Z - 1f) < 0.01f)));
            Check(PlacementPatch.Snap(open, 14f, strake, -2f, out string why) is float free && Mathf.Abs(free - 1f) < 0.01f, $"a strake snaps to the free span on the hull ({why})");
            ShipModel unplanked = new ShipModel(ReferenceShip().Where(p => !((p.Def.Role == PartRole.Strake || p.Def.Role == PartRole.Hull) && Mathf.Abs(p.Z - 1f) < 0.01f)));
            Check(PlacementPatch.Snap(unplanked, 14f, strake, 1f, out why) == null && why == "$sb_msg_needhull", $"a strake with no hull planking under it is refused ({why})");
        }

        internal static IEnumerator Sail() {
            if (ship == null) {
                AutoTest.Fail("no ship");
                yield break;
            }
            Player player = Player.m_localPlayer;
            Ship vanilla = ship.GetComponent<Ship>();
            TailWind(ship);
            yield return TakeHelm(ship);
            AutoTest.Shot("helm");

            Vector3 start = ship.transform.position;
            vanilla.Forward();
            vanilla.Forward();
            vanilla.Forward();
            float maxSpeed = 0f;
            for (int i = 0; i < 40; i++) {
                yield return new WaitForSeconds(0.5f);
                maxSpeed = Mathf.Max(maxSpeed, ship.GetComponent<Rigidbody>().linearVelocity.magnitude);
                if (i == 20) {
                    AutoTest.Shot("sailing");
                }
            }
            float moved = Vector3.Distance(Flat(ship.transform.position), Flat(start));
            AutoTest.Log($"sailed {moved:0.0} m in 20 s, top speed {maxSpeed:0.0} m/s, wind {EnvMan.instance.GetWindIntensity():0.00}, speed setting {vanilla.GetSpeedSetting()}");
            Check(moved > 8f, $"the ship sails under full sail ({moved:0.0} m in 20 s)");
            Check(ship.transform.up.y > 0.9f, "the ship stays upright under sail");
            EnvMan.instance.ResetDebugWind();
            vanilla.Stop();
            player.AttachStop();
            yield return new WaitForSeconds(1f);
        }

        internal static IEnumerator HaulOut() {
            if (ship == null || slipway == null) {
                AutoTest.Fail("no ship or slipway");
                yield break;
            }
            WearNTear wear = ship.GetComponent<WearNTear>();
            float max = wear.m_health;
            wear.ApplyDamage(max * 0.2f);
            yield return new WaitForSeconds(1f);
            AutoTest.Log($"ship health {ship.Nview.GetZDO().GetFloat(ZDOVars.s_health, max):0} of {max:0}");

            yield return DockAndHaulOut();
            Check(BakedShip.Instances.Count == 0, $"{BakedShip.Instances.Count} ships left after hauling out");
            Check(slipway.Parts.Count == expectedPieces, $"{slipway.Parts.Count} pieces back on the slipway");
            Check(BlueprintStore.Count == 0, $"{BlueprintStore.Count} blueprints left after hauling out");
            Check(slipway.Parts.All(p => p.Creator == playerId), "every piece kept its builder");
            float fraction = slipway.Parts.Average(p => p.HealthFraction);
            Check(Mathf.Abs(fraction - 0.8f) < 0.05f, $"the pieces carry the ship's damage ({fraction:P0} health)");
            Check(slipway.Stats.CanLaunch, "the hauled-out ship can be launched again");
            yield return new WaitForSeconds(1.5f);
            Dictionary<string, int> cargo = Totals(Barrels(slipway).Select(b => b.GetInventory()));
            AutoTest.Log($"barrels after hauling out hold {Show(cargo)}");
            Check(Same(cargo, Expected(true)), "the hold's cargo went back into the barrels");
            Check(TierSteps.CrateContents(slipway.transform.position, 20f, out int crates).Count == 0 && crates == 0, "nothing spilled into crates");
            yield return MoveTo(slipway.transform.TransformPoint(-6f, 2.5f, -6f), slipway.transform.TransformPoint(0f, 1.5f, 0f), false);
            AutoTest.Shot("hauled out");
        }
    }
}
