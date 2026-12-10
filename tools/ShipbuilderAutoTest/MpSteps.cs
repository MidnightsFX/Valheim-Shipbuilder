using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Ships;
using Shipbuilder.modules.Slipways;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using ValheimAutoTest;

namespace ShipbuilderAutoTest {

    // A run of two players, hosted or on a dedicated server. The first player builds, loads and launches a ship; the
    // second checks that its copy agrees and takes the ship over; the first puts cargo in its hold; the second hauls
    // it out again.
    internal static class MpSteps {
        private const float Wait = 240f;

        internal static bool Enabled => AutoTest.Role != "";

        private static bool Builder => AutoTest.Role == "host" || (AutoTest.Role == "client1" && AutoTest.Signalled("server.ready"));

        private static string Prefix => Builder ? "builder" : "watcher";

        private static string SyncFile(string name) => Path.Combine(AutoTest.Setting("SYNC"), "sb_" + name + ".txt");

        private static void Put(string name, string text) => File.WriteAllText(SyncFile(name), text);

        private static string Get(string name) => File.Exists(SyncFile(name)) ? File.ReadAllText(SyncFile(name)).Trim() : "";

        private static string V(Vector3 v) => string.Join(";", new[] { v.x, v.y, v.z }.Select(f => f.ToString("R", CultureInfo.InvariantCulture)));

        private static Vector3 V(string s) {
            float[] f = s.Split(';').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            return new Vector3(f[0], f[1], f[2]);
        }

        private static IEnumerator Signal(string name) {
            AutoTest.Signal("sb." + name);
            yield return null;
        }

        private static IEnumerator Await(string name) {
            bool came = false;
            yield return AutoTest.WaitSignal("sb." + name, Wait, ok => came = ok);
            if (came == false) {
                AutoTest.Fail($"{Prefix}: signal {name} never came");
            }
        }

        private static void Check(bool ok, string what) {
            if (ok) {
                AutoTest.Log($"ok: {Prefix}: {what}");
            } else {
                AutoTest.Fail($"{Prefix}: {what}");
            }
        }

        private static long PartHash(ShipModel model) {
            ZPackage pkg = new ZPackage();
            foreach (PartRecord p in model.Parts.OrderBy(p => p.Def.PrefabHash).ThenBy(p => p.Z).ThenBy(p => p.X)) {
                pkg.Write(p.Def.PrefabHash);
                pkg.Write(Mathf.RoundToInt(p.X * 1000f));
                pkg.Write(Mathf.RoundToInt(p.Z * 1000f));
            }
            return Shipbuilder.modules.Blueprints.XxHash64.Hash(pkg.GetArray());
        }

        private static Dictionary<string, int> BarrelCargo(Slipway slipway) => ShipSteps.Totals(ShipSteps.Barrels(slipway).Select(b => b.GetInventory()));

        private static Dictionary<string, int> HoldCargo(BakedShip ship) => ShipSteps.Totals(new[] { ShipSteps.Hold(ship).GetInventory() });

        private static IEnumerator Until(System.Func<bool> condition, float seconds) {
            float until = Time.time + seconds;
            while (condition() == false && Time.time < until) {
                yield return new WaitForSeconds(0.25f);
            }
        }

        internal static IEnumerator Build() {
            if (Builder) {
                yield return ShipSteps.PlaceSlipway();
                yield return ShipSteps.Build();
                Slipway slipway = ShipSteps.slipway;
                if (slipway == null) {
                    yield break;
                }
                ShipSteps.FillBarrels(slipway);
                Put("slipway", V(slipway.transform.position));
                Put("parthash", PartHash(slipway.Current).ToString("x16"));
                yield return Signal("built");
            } else {
                yield return Await("built");
                Vector3 at = V(Get("slipway"));
                yield return ShipSteps.Arrive(at + Vector3.up * 2f + new Vector3(-8f, 0f, -8f), at);
                yield return Until(() => Slipway.Instances.Any(s => s.Parts.Count == ShipSteps.TestBuildPieces), 60f);
                Slipway slipway = Slipway.Instances.OrderBy(s => Vector3.Distance(s.transform.position, at)).FirstOrDefault();
                ShipSteps.slipway = slipway;
                Check(slipway != null && Vector3.Distance(slipway.transform.position, at) < 0.5f, "the builder's slipway is here");
                Check(slipway != null && slipway.Parts.Count == ShipSteps.TestBuildPieces, $"sees {slipway?.Parts.Count} pieces on the slipway");
                string theirs = Get("parthash");
                string mine = slipway == null ? "" : PartHash(slipway.Current).ToString("x16");
                Check(theirs == mine, $"the pieces match the builder's ({mine} vs {theirs})");
                Check(slipway != null && slipway.Stats.CanLaunch, "the ship can be launched");
                yield return Until(() => slipway != null && ShipSteps.Same(BarrelCargo(slipway), ShipSteps.Expected(false)), 15f);
                Check(slipway != null && ShipSteps.Same(BarrelCargo(slipway), ShipSteps.Expected(false)), $"sees the builder's cargo in the barrels ({(slipway == null ? "" : ShipSteps.Show(BarrelCargo(slipway)))})");
                yield return Signal("watching");
            }
        }

        internal static IEnumerator Launch() {
            Slipway slipway = ShipSteps.slipway;
            if (slipway == null) {
                AutoTest.Fail($"{Prefix}: no slipway");
                yield break;
            }
            if (Builder) {
                yield return Await("watching");
                yield return Await("onboard");
                yield return ShipSteps.StandBeside();
                AutoTest.RunCommand("sb-launch");
                yield return new WaitForSeconds(5f);
                Check(slipway.Parts.Count == ShipSteps.TestBuildPieces && BakedShip.Instances.Count == 0, "launch is refused while someone stands on the ship");
                yield return Signal("refused");
                yield return Await("ashore");
                yield return Signal("go");
                AutoTest.RunCommand("sb-launch");
            } else {
                yield return Await("watching");
                yield return ShipSteps.StandOn(slipway.Anchor(0f) + slipway.transform.up * 0.5f);
                yield return Signal("onboard");
                yield return Await("refused");
                yield return ShipSteps.StandBeside();
                yield return Signal("ashore");
                yield return Await("go");
                AutoTest.RunCommand("sb-launch");
            }
            yield return Until(() => slipway.Parts.Count == 0 && BakedShip.Instances.Count > 0 && BakedShip.Instances[0].Model != null, 15f);
            yield return Until(() => BakedShip.Instances.Count > 0 && BakedShip.Instances[0].Sliding == false, 40f);
            yield return new WaitForSeconds(3f);
            Check(BakedShip.Instances.Count == 1, $"exactly one ship after both pressed launch ({BakedShip.Instances.Count})");
            Check(slipway.Parts.Count == 0, $"no pieces left on the slipway ({slipway.Parts.Count})");
            Check(BakedShip.Instances.FirstOrDefault()?.Model != null, "the ship was built from its blueprint");
            if (BakedShip.Instances.Count > 0) {
                foreach ((bool ok, string what) in ShipSteps.Looks(BakedShip.Instances[0])) {
                    Check(ok, what);
                }
            }
            if (Builder) {
                AutoTest.RunCommand("sb-ships");
                yield return new WaitForSeconds(3f);
                Check(AutoTest.FindLog("sb-ships ships=1 blueprints=1").Count > 0, "the server holds one ship and one blueprint");
            }
            AutoTest.Shot($"{Prefix} launched");
            yield return Signal(Prefix + ".launched");
            yield return Await((Builder ? "watcher" : "builder") + ".launched");
        }

        internal static IEnumerator Sail() {
            BakedShip ship = BakedShip.Instances.FirstOrDefault();
            if (ship == null) {
                AutoTest.Fail($"{Prefix}: no ship");
                yield break;
            }
            Ship vanilla = ship.GetComponent<Ship>();
            if (Builder) {
                ShipSteps.TailWind(ship);
                yield return ShipSteps.TakeHelm(ship);
                vanilla.Forward();
                vanilla.Forward();
                vanilla.Forward();
                yield return new WaitForSeconds(20f);
                Put("sailed", V(ship.transform.position) + "|" + vanilla.GetSpeedSetting() + "|" + vanilla.m_sailForceFactor.ToString("R", CultureInfo.InvariantCulture));
                yield return Signal("sailed");
                yield return Await("compared");
                EnvMan.instance.ResetDebugWind();
            } else {
                yield return Await("sailed");
                string[] theirs = Get("sailed").Split('|');
                float apart = Vector3.Distance(V(theirs[0]), ship.transform.position);
                Check(apart < 5f, $"the ship is where the builder sees it ({apart:0.0} m apart)");
                Check(vanilla.GetSpeedSetting().ToString() == theirs[1], $"same sail setting ({vanilla.GetSpeedSetting()} vs {theirs[1]})");
                Check(Mathf.Abs(vanilla.m_sailForceFactor - float.Parse(theirs[2], CultureInfo.InvariantCulture)) < 1e-6f, "same sailing stats as the builder");
                AutoTest.Shot("watcher sailing");
                yield return Signal("compared");
            }
        }

        internal static IEnumerator HandOver() {
            BakedShip ship = BakedShip.Instances.FirstOrDefault();
            if (ship == null) {
                AutoTest.Fail($"{Prefix}: no ship");
                yield break;
            }
            Ship vanilla = ship.GetComponent<Ship>();
            if (Builder) {
                vanilla.Stop();
                Player.m_localPlayer.AttachStop();
                yield return Await("aboard");
                yield return ShipSteps.Arrive(ShipSteps.slipway.transform.TransformPoint(-8f, 2f, -4f), ShipSteps.slipway.transform.position);
                yield return Signal("left");
                yield return Await("owner");
                Check(ship == null || ship.Nview.IsOwner() == false, "gave the ship to the player aboard");
            } else {
                yield return ShipSteps.StandOn(ship.transform.TransformPoint(0f, ship.Header.DeckCenter.y + 0.6f, 0.5f));
                yield return Signal("aboard");
                yield return Await("left");
                yield return Until(() => ship.Nview.IsOwner(), 20f);
                Check(ship.Nview.IsOwner(), "took over the ship once its builder stepped off");
                Check(Mathf.Abs(ship.GetComponent<Rigidbody>().mass - ship.Header.Mass) < 0.01f, "the new owner sails it with the same mass");
                yield return Signal("owner");
            }
        }

        // Opening the hold hands the ship to whoever opens it, as the Karve's chest does: the builder boards, opens
        // it and adds to it; the other player sees the cargo and gets the ship back once the builder steps off.
        internal static IEnumerator Cargo() {
            BakedShip ship = BakedShip.Instances.FirstOrDefault();
            if (ship == null) {
                AutoTest.Fail($"{Prefix}: no ship");
                yield break;
            }
            yield return Until(() => ShipSteps.Same(HoldCargo(ship), ShipSteps.Expected(false)), 15f);
            Check(ShipSteps.Same(HoldCargo(ship), ShipSteps.Expected(false)), $"the hold carries the barrels' cargo ({ShipSteps.Show(HoldCargo(ship))})");
            if (Builder) {
                Check(ship.Nview.IsOwner() == false, "the other player owns the ship before the hold is opened");
                HoldProxy barrel = ship.GetComponentsInChildren<HoldProxy>().First();
                yield return ShipSteps.StandOn(barrel.transform.position + ship.transform.right * (barrel.transform.localPosition.x > 0f ? -0.9f : 0.9f) + Vector3.up * 0.5f);
                yield return ShipSteps.OpenHold(ship);
                Check(ship.Nview.IsOwner(), "opening the hold hands the ship to whoever opened it");
                ShipSteps.Hold(ship).GetInventory().AddItem("Flint", ShipSteps.FlintAddedAtSea, 1, 0, 0L, "", false);
                yield return new WaitForSeconds(0.5f);
                AutoTest.Shot("builder hold open");
                InventoryGui.instance.Hide();
                yield return new WaitForSeconds(1.5f);
                yield return ShipSteps.StandBeside();
                yield return Signal("cargo.added");
                yield return Await("cargo.seen");
            } else {
                yield return Await("cargo.added");
                yield return Until(() => ShipSteps.Same(HoldCargo(ship), ShipSteps.Expected(true)), 15f);
                Check(ShipSteps.Same(HoldCargo(ship), ShipSteps.Expected(true)), $"sees what the builder put in the hold ({ShipSteps.Show(HoldCargo(ship))})");
                yield return Until(() => ship.Nview.IsOwner(), 15f);
                Check(ship.Nview.IsOwner(), "gets the ship back once the builder steps off");
                yield return Signal("cargo.seen");
            }
        }

        internal static IEnumerator HaulOut() {
            Slipway slipway = ShipSteps.slipway;
            if (slipway == null) {
                AutoTest.Fail($"{Prefix}: no slipway");
                yield break;
            }
            if (Builder) {
                yield return Await("hauled");
                yield return Until(() => slipway.Parts.Count == ShipSteps.TestBuildPieces && BakedShip.Instances.Count == 0, 20f);
                Check(BakedShip.Instances.Count == 0, "the ship is gone after the haul-out");
                Check(slipway.Parts.Count == ShipSteps.TestBuildPieces, $"sees the pieces back on the slipway ({slipway.Parts.Count})");
                long me = Player.m_localPlayer.GetPlayerID();
                Check(slipway.Parts.All(p => p.Creator == me), "every piece still names the builder");
                yield return Until(() => ShipSteps.Same(BarrelCargo(slipway), ShipSteps.Expected(true)), 10f);
                Check(ShipSteps.Same(BarrelCargo(slipway), ShipSteps.Expected(true)), $"the cargo is back in the barrels ({ShipSteps.Show(BarrelCargo(slipway))})");
                AutoTest.RunCommand("sb-ships");
                yield return new WaitForSeconds(3f);
                Check(AutoTest.FindLog("sb-ships ships=0 blueprints=0").Count > 0, "the server dropped the ship and its blueprint");
                AutoTest.Shot("builder hauled out");
            } else {
                yield return ShipSteps.DockAndHaulOut();
                Check(slipway.Parts.Count == ShipSteps.TestBuildPieces, $"hauled the ship out ({slipway.Parts.Count} pieces)");
                yield return Until(() => ShipSteps.Same(BarrelCargo(slipway), ShipSteps.Expected(true)), 10f);
                Check(ShipSteps.Same(BarrelCargo(slipway), ShipSteps.Expected(true)), $"the cargo is back in the barrels ({ShipSteps.Show(BarrelCargo(slipway))})");
                yield return Signal("hauled");
            }
        }

        // The builder relaunches and owns the ship; the watcher sinks it. The owner drops the crates and the server,
        // which only hears that the ship is gone, lets its blueprint go.
        internal static IEnumerator Wreck() {
            Slipway slipway = ShipSteps.slipway;
            if (slipway == null) {
                AutoTest.Fail($"{Prefix}: no slipway");
                yield break;
            }
            if (Builder) {
                yield return ShipSteps.StandBeside();
                AutoTest.RunCommand("sb-launch");
                yield return Until(() => BakedShip.Instances.Count == 1 && BakedShip.Instances[0].Model != null && BakedShip.Instances[0].Sliding == false, 50f);
            } else {
                yield return Until(() => BakedShip.Instances.Count == 1 && BakedShip.Instances[0].Model != null && BakedShip.Instances[0].Sliding == false, 60f);
            }
            BakedShip ship = BakedShip.Instances.FirstOrDefault();
            if (ship == null || ship.Model == null) {
                AutoTest.Fail($"{Prefix}: the relaunched ship never came");
                yield break;
            }
            ShipModel model = ship.Model;
            if (Builder) {
                yield return Signal("relaunched");
            } else {
                yield return Await("relaunched");
                Check(ship.Nview.IsOwner() == false, "the builder owns the relaunched ship");
                HitData hit = new HitData { m_toolTier = 100 };
                hit.m_damage.m_blunt = ship.GetComponent<WearNTear>().m_health * 10f;
                hit.m_point = ship.transform.position;
                ship.GetComponent<WearNTear>().Damage(hit);
            }
            Vector3 at = ship.transform.position;
            yield return Until(() => BakedShip.Instances.Count == 0, 15f);
            Check(BakedShip.Instances.Count == 0, "the wrecked ship is gone");
            yield return new WaitForSeconds(3f);
            Dictionary<string, int> got = TierSteps.CrateContents(at, 40f, out int crates);
            Dictionary<string, int> expected = TierSteps.WreckExpected(model, Shipbuilder.ValConfig.WreckRefundShare.Value, ShipSteps.Expected(true));
            AutoTest.Log($"{Prefix}: {crates} crates holding {ShipSteps.Show(got)}; expected {ShipSteps.Show(expected)}");
            Check(crates > 0 && ShipSteps.Same(got, expected), "the wreck left its share of materials and all its cargo in crates");
            AutoTest.Shot($"{Prefix} wreck");
            if (Builder) {
                int before = AutoTest.FindLog("sb-ships ships=0 blueprints=0").Count;
                AutoTest.RunCommand("sb-ships");
                yield return new WaitForSeconds(3f);
                Check(AutoTest.FindLog("sb-ships ships=0 blueprints=0").Count > before, "the server let the wrecked ship's blueprint go");
                yield return Signal("counted");
            } else {
                yield return Await("counted");
            }
        }
    }
}
