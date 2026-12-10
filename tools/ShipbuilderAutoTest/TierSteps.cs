using Shipbuilder.modules.Blueprints;
using Shipbuilder.modules.Geometry;
using Shipbuilder.modules.Parts;
using Shipbuilder.modules.Ships;
using Shipbuilder.modules.Slipways;
using Shipbuilder.modules.Tiers;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using ValheimAutoTest;
using static ShipbuilderAutoTest.ShipSteps;

namespace ShipbuilderAutoTest {

    // Every tier's own ship, mixed-tier rules, the Great Slipway, Ashlands water and what a ship gives back.
    internal static class TierSteps {
        private static Slipway great;

        internal static IEnumerator TierShips() {
            Piece[] hammer = ObjectDB.instance.GetItemPrefab("Hammer").GetComponent<ItemDrop>().m_itemData.m_shared.m_buildPieces.m_pieces
                .Select(p => p.GetComponent<Piece>()).ToArray();
            ShipStats previous = null;
            int previousPlanks = 0;
            float previousCarving = 0f;
            Check(Carvings.Loaded == 14, $"a bow and a stern carving for every tier but the plain Meadows load from the asset bundle ({Carvings.Loaded} of 14)");
            Check(ShipTextures.Loaded == 48, $"the mod's 48 ship textures load ({ShipTextures.Loaded})");
            for (int level = 0; level < TierRegistry.Keys.Length; level++) {
                ShipTier tier = TierRegistry.Get(level);
                ShipModel model = new ShipModel(Records(level, 42f));
                ShipStats stats = ShipStats.Compute(model, 300);
                AutoTest.Log($"{tier.Key}: {model.Parts.Count} pieces, length {stats.Length:0.0} of {tier.MaxLength}, beam {stats.Beam:0.0} of {tier.MaxBeam}, health {stats.MaxHealth:0}, weight {stats.Weight:0}, draft {stats.Draft:0.00} of {stats.Depth:0.00}, sail {stats.SailArea:0}, ashlands {stats.AshlandsReady}, problems [{string.Join(", ", stats.Problems)}]");
                Check(stats.CanLaunch, $"the largest {tier.Key} ship can launch");
                Check(stats.Length <= tier.MaxLength + 0.01f && stats.Length > tier.MaxLength - tier.SegmentLength - 0.01f, $"the largest {tier.Key} ship comes within one segment of its length limit ({stats.Length:0.0} of {tier.MaxLength})");
                Check(Mathf.Abs(stats.Beam - tier.MaxBeam) < 0.05f, $"the wide {tier.Key} rib gives the tier's full beam ({stats.Beam:0.00})");
                Check(model.Keels.All(k => Mathf.Approximately(k.Length, tier.SegmentLength)), $"{tier.Key} keel pieces are {tier.SegmentLength} m long");
                Check(stats.AshlandsReady == tier.AshlandsReady, $"a {tier.Key} hull {(tier.AshlandsReady ? "is" : "is not")} ready for Ashlands water");
                if (previous != null) {
                    Check(stats.MaxHealth > previous.MaxHealth, $"the largest {tier.Key} ship is stronger than the tier below ({stats.MaxHealth:0} against {previous.MaxHealth:0})");
                    Check(stats.Depth > previous.Depth + 0.2f, $"a {tier.Key} hull is taller than the tier below ({stats.Depth:0.00} against {previous.Depth:0.00} m)");
                }
                previous = stats;

                int planks = model.HullPlanks;
                PartRecord hull = model.Of(PartRole.Hull).OrderBy(p => Mathf.Abs(p.Z - model.Mid)).First();
                float proud = Proud(model, hull);
                PartGeometry keelLook = PartBuilder.Build(model, model.Keels[0]);
                PartGeometry bowLook = PartBuilder.Build(model, model.Bow);
                PartGeometry sternLook = PartBuilder.Build(model, model.Stern);
                PartGeometry mastLook = PartBuilder.Build(model, model.Of(PartRole.Mast).First());
                PartGeometry railLook = PartBuilder.Build(model, model.Of(PartRole.Rail).First());
                PartGeometry hullLook = PartBuilder.Build(model, hull);
                int vertices = model.Parts.Sum(p => PartBuilder.Build(model, p).Meshes.Values.Sum(m => m.Vertices.Count));
                float bowHigh = bowLook.Meshes.Values.SelectMany(m => m.Vertices).Max(v => v.y);
                float sternHigh = sternLook.Meshes.Values.SelectMany(m => m.Vertices).Max(v => v.y);
                AutoTest.Log($"{tier.Key} detail: {planks} planks a side and {model.StrakePlanks} in the strake, standing out up to {proud:0.000} m; {vertices} vertices in its pieces; "
                    + $"keel metal {Count(keelLook, MatKind.Metal)}, carvings {Count(bowLook, MatKind.ProwCarving)} and {Count(sternLook, MatKind.SternCarving)}, rope {Count(bowLook, MatKind.Rope)}, metal {Count(bowLook, MatKind.Metal)}, glow {Count(bowLook, MatKind.Glow)}, "
                    + $"mast bands {Count(mastLook, MatKind.Metal) + Count(mastLook, MatKind.Glow) + Count(mastLook, MatKind.Rope)}, rail metal {Count(railLook, MatKind.Metal) + Count(railLook, MatKind.Glow)}; "
                    + $"bow reaches {bowHigh - HullMath.EndTop(model, true):+0.00} m and stern {sternHigh - HullMath.EndTop(model, false):+0.00} m above their top edges");
                Check(planks >= previousPlanks && (level > 0 || planks == 4) && (level < TierRegistry.Keys.Length - 1 || planks == 10), $"a {tier.Key} hull has {planks} planks a side, more or as many as the tier below");
                previousPlanks = planks;
                Check(proud > 0.03f && proud < 0.04f, $"the {tier.Key} planks are lapped, each standing out over the one below it ({proud:0.000} m)");
                Check((Count(keelLook, MatKind.Metal) > 0) == (level >= 1), $"a {tier.Key} keel {(level >= 1 ? "has" : "has no")} metal fittings");
                if (level == 0) {
                    Check(Count(bowLook, MatKind.ProwCarving) == 0 && Count(sternLook, MatKind.SternCarving) == 0, "a Meadows ship's bow and stern carry no carving");
                    Check(bowHigh < HullMath.EndTop(model, true) + 0.15f && sternHigh < HullMath.EndTop(model, false) + 0.15f, "the Meadows stems end at the top edge and its trim");
                } else {
                    Check(Count(bowLook, MatKind.ProwCarving) > 0 && Count(sternLook, MatKind.SternCarving) > 0 && Count(bowLook, MatKind.SternCarving) == 0, $"a {tier.Key} ship carries its tier's own carving on the bow and on the stern");
                    Check(bowHigh > HullMath.EndTop(model, true) + 0.3f && sternHigh > HullMath.EndTop(model, false) + 0.3f, $"the {tier.Key} stems rise above the top edge");
                }
                Check((Count(bowLook, MatKind.Rope) > 0) == (level == 0) && (Count(mastLook, MatKind.Glow) > 0) == (level == 5 || level == 6), $"{tier.Key} fittings are {(level == 0 ? "rope" : level == 5 || level == 6 ? "glowing metal" : "metal")}");
                int crossing = model.Parts.Select(part => PartBuilder.Build(model, part)).Sum(g => g.Meshes.TryGetValue(MatKind.Wood, out MeshData planks) ? StripCrossings(planks) : 0);
                Check(crossing == 0, $"every {tier.Key} plank, deck board and barrel stave keeps to one strip of the planks texture ({crossing} triangles cross)");
                string wood = ShipTextures.Wood(level);
                string metal = ShipTextures.Metal(level);
                Check(TextureOf(MatKind.Wood, hullLook) == $"sb_planks_{wood}" && TextureOf(MatKind.Dark, keelLook) == $"sb_timber_{wood}"
                    && (level == 0 || TextureOf(MatKind.Metal, keelLook) == $"sb_metal_{metal}"), $"{tier.Key} planks, timber and fittings wear the {wood} and {metal} textures");
                if (level == 5 || level == 6) {
                    Check(ShipMaterials.Get(MatKind.Glow, mastLook).GetTexture("_EmissionMap")?.name == $"sb_metal_{metal}_e", $"{tier.Key} fittings glow only along their veins or cracks");
                }
                Check(vertices < 100000, $"a {tier.Key} ship's pieces stay under 100000 vertices ({vertices})");
                Rig(level, tier, model, stats);

                // Measured against the vanilla boats: the Karve floats a third of its hull deep with its floor
                // 0.2 m above the water, the Drakkar half its hull with its floor 0.8 m up, and its bow 10 m high.
                float deck = model.DeckAt(model.Mid);
                float bow = HullMath.EndTop(model, true);
                AutoTest.Log($"{tier.Key} heights above the water: keel {-stats.Draft - model.Keels.Max(k => k.Shape.KeelSize):+0.00;-0.00}, deck {deck - stats.Draft:+0.00}, top edge {stats.Depth - stats.Draft:+0.00}, bow {bow - stats.Draft:+0.00}; deck at {deck / stats.Depth:0.00} and waterline at {stats.Draft / stats.Depth:0.00} of the side's height");
                float strake = tier.Profile.StrakeHeight;
                Check(Mathf.Abs(stats.Depth - tier.Profile.Depth - strake) < 0.01f, $"a {tier.Key} ship is {tier.Profile.Depth} m deep amidships with {strake} m of strake on top");
                Check(deck / stats.Depth >= 0.49f && deck / stats.Depth <= 0.69f, $"the {tier.Key} deck is between half and two thirds of the side's height up");
                Check(stats.Draft / stats.Depth >= 0.29f && stats.Draft / stats.Depth <= 0.51f, $"a {tier.Key} ship floats with a third to a half of its side under water");
                Check(deck - stats.Draft >= 0.15f && deck - stats.Draft <= 1f, $"the {tier.Key} deck is a little above the water ({deck - stats.Draft:0.00} m)");
                Check(Mathf.Abs(bow - stats.Depth - tier.Profile.SheerRise) < 0.05f, $"the {tier.Key} bow rises its tier's sheer rise above the top edge ({bow - stats.Depth:0.00} m)");
                ShipModel bare = new ShipModel(model.Parts.Where(p => p.Def.Role != PartRole.Strake));
                ShipStats bareStats = ShipStats.Compute(bare, 300);
                Check(bareStats.CanLaunch && Mathf.Abs(bareStats.Depth - tier.Profile.Depth) < 0.01f && bareStats.Draft < stats.Draft && bare.DeckAt(bare.Mid) < deck, $"without strakes a {tier.Key} hull is {tier.Profile.Depth} m deep and floats higher, with a lower deck");

                // Where the crew stands, measured against the Drakkar: a floor that rises with the sheer, steps up
                // to a hold-fast on the bow's carving, a helm high enough to see over the stern, and a walkway to
                // shoot over the side from.
                float floorMid = model.FloorAt(model.Mid);
                float floorEnd = model.FloorAt(model.KeelMax);
                float sideMid = model.Top(model.Mid) - floorMid;
                float sideEnd = model.Top(model.KeelMax) - floorEnd;
                PartRecord helm = model.Of(PartRole.Helm).First();
                float seat = PartBuilder.HelmSeat(model, helm.Z);
                float raised = seat - model.FloorAt(helm.Z);
                float sternTop = Enumerable.Range(0, 41).Select(i => HullMath.EndEdge(model, false, i / 40f)).Where(e => e.x > 0.5f).Select(e => e.y).DefaultIfEmpty(0f).Max();
                List<PartBuilder.Tread> treads = PartBuilder.EndTreads(model, true);
                PartBuilder.Tread step = treads.LastOrDefault();
                Vector3 hold = Ornaments.HoldFast(model, out _, out _);
                float reach = treads.Count > 0 ? (hold - new Vector3(0f, step.Y, step.Z1)).magnitude : float.NaN;
                float carving = bowHigh - HullMath.EndTop(model, true);
                PartGeometry strakeLook = PartBuilder.Build(model, model.Strakes[0]);
                AutoTest.Log($"{tier.Key} crew: floor rises {floorEnd - floorMid:0.00} m to the keel's ends, side {sideMid:0.00} m above it amidships and {sideEnd:0.00} m there; "
                    + $"{treads.Count} treads up the bow to {step.Y:0.00} m, {reach:0.00} m from the hold-fast at {hold.y:0.00} m; helm seat {raised:0.00} m above the floor, eyes {seat + 1.8f - sternTop:+0.00} m over the stern; "
                    + $"walkway {model.LedgeAt(model.Mid):0.00} m up{(model.HasBench(model.Mid) ? " with a bench" : "")}; carving {carving:0.00} m above the bow's top edge; trim {Count(strakeLook, MatKind.Trim)} vertices a strake");
                Check(floorEnd >= floorMid - 0.001f && (level < 4 || sideEnd < sideMid + 0.6f), $"the {tier.Key} floor rises towards the ends with the sheer ({floorEnd - floorMid:0.00} m)");
                Check(level == 0 ? Ornaments.Of(model, true).Carved == false : treads.Count > 0 && reach + 0.6f <= 4.5f,
                    level == 0 ? "the plain Meadows bow has no hold-fast" : $"from the top of the {tier.Key} bow's floor a player can reach the hold-fast ({reach:0.00} m)");
                Check(seat + 1.8f >= sternTop + 0.2f && (level > 0 || raised == 0f), $"the {tier.Key} helmsman sits high enough to see over the stern ({raised:0.00} m up)");
                Check((model.LedgeAt(model.Mid) > 0f) == (level >= 5), $"a {tier.Key} hull {(level >= 5 ? "has" : "has no")} walkway along its sides");
                Check(Count(strakeLook, MatKind.Trim) > 0 && Count(bowLook, MatKind.Trim) > 0, $"the {tier.Key} top edge has a trim all the way round");
                Check(level == 0 || carving > previousCarving + 0.05f, $"the {tier.Key} bow carving stands higher than the tier below's ({carving:0.00} m against {previousCarving:0.00} m)");
                previousCarving = carving;

                Piece keel = ZNetScene.instance.GetPrefab($"SB_Keel_{tier.Key}")?.GetComponent<Piece>();
                Check(keel != null && hammer.Contains(keel), $"the hammer offers the {tier.Key} keel");
                Check(keel != null && keel.m_resources.Any(r => r.m_resItem?.name == tier.Wood) && keel.m_resources.Any(r => r.m_resItem?.name == tier.Reinforcement), $"a {tier.Key} keel costs {tier.Wood} and {tier.Reinforcement}");
                Piece sail = ZNetScene.instance.GetPrefab($"SB_Sail_{tier.Key}")?.GetComponent<Piece>();
                Check(sail != null && sail.m_resources.Any(r => r.m_resItem?.name == tier.SailCloth), $"a {tier.Key} sail costs {tier.SailCloth}");
                Check(PartCatalog.All.Count(d => d.TierLevel == level) == 14, $"{tier.Key} has every piece");
                Container barrel = ZNetScene.instance.GetPrefab($"SB_Barrel_{tier.Key}")?.GetComponent<Container>();
                Check(barrel != null && barrel.m_width == tier.BarrelWidth && barrel.m_height == tier.BarrelHeight, $"a {tier.Key} barrel holds {tier.BarrelWidth} by {tier.BarrelHeight} slots");
                Check(barrel != null && barrel.GetComponent<Piece>().m_resources.Any(r => r.m_resItem?.name == tier.Wood), $"a {tier.Key} barrel costs {tier.Wood}");
                Check(stats.HoldSlots == ShipStats.Rows(stats.BarrelSlots, Shipbuilder.ValConfig.MaxHoldSlots.Value) * 8 && stats.HoldSlots <= Shipbuilder.ValConfig.MaxHoldSlots.Value, $"the largest {tier.Key} ship has a hold of {stats.HoldSlots} slots for {stats.BarrelSlots} barrel slots");
            }
            Check(TierRegistry.Keys.Select(k => TierRegistry.Get(System.Array.IndexOf(TierRegistry.Keys, k)).WoodColor).Distinct().Count() == TierRegistry.Keys.Length, "every tier has its own wood colour");
            Check(Enumerable.Range(0, TierRegistry.Keys.Length).Select(l => TierShape.Current(l)).Select(s => (s.Deadrise, s.Bilge, s.Flare)).Distinct().Count() == TierRegistry.Keys.Length, "every tier has its own hull profile");

            // A Black Forest rib on a Meadows ship: the hull bends from one tier's profile to the other's.
            List<PartRecord> mixed = Records(0, 14f);
            PartRecord swapped = mixed.First(p => p.Def.Role == PartRole.Rib && p.Def.WidthKey == "Wide");
            PartDef forest = PartCatalog.Get("SB_Rib_BlackForest_Narrow");
            swapped.Def = forest;
            swapped.Shape = forest.Shape;
            ShipModel mixedModel = new ShipModel(mixed);
            ShipStats mixedStats = ShipStats.Compute(mixedModel, 300);
            Check(mixedStats.CanLaunch, $"a Meadows ship with a Black Forest rib can launch ({string.Join(", ", mixedStats.Problems)})");
            PartRecord neighbour = mixedModel.Ribs.Where(r => r != swapped).OrderBy(r => Mathf.Abs(r.Z - swapped.Z)).First();
            HullSection atForest = mixedModel.SectionAt(swapped.Z);
            HullSection atMeadows = mixedModel.SectionAt(neighbour.Z);
            HullSection between = mixedModel.SectionAt((swapped.Z + neighbour.Z) * 0.5f);
            AutoTest.Log($"deadrise at the Black Forest rib {atForest.Deadrise:0.0}, between {between.Deadrise:0.0}, at the Meadows rib {atMeadows.Deadrise:0.0}");
            Check(Mathf.Abs(atForest.Deadrise - forest.Shape.Deadrise) < 0.01f, "the hull takes the Black Forest profile at its rib");
            Check(between.Deadrise > Mathf.Min(atForest.Deadrise, atMeadows.Deadrise) + 0.01f && between.Deadrise < Mathf.Max(atForest.Deadrise, atMeadows.Deadrise) - 0.01f, "the hull blends between the two profiles");

            List<PartRecord> wide = Records(0, 14f);
            PartDef north = PartCatalog.Get("SB_Rib_DeepNorth_Wide");
            PartRecord rib = wide.First(p => p.Def.Role == PartRole.Rib && p.Def.WidthKey == "Wide");
            rib.Def = north;
            rib.Shape = north.Shape;
            Check(Has(ShipStats.Compute(new ShipModel(wide), 300), "$sb_problem_toowide"), "a Deep North wide rib is too wide for a Meadows keel");

            // A Black Forest ship with one keel piece of Meadows wood is held to the Meadows length.
            List<PartRecord> weak = Records(1, 14f);
            PartRecord forestKeel = weak.First(p => p.Def.Role == PartRole.Keel);
            weak.Remove(forestKeel);
            PartDef meadowsKeel = PartCatalog.Get("SB_Keel_Meadows");
            weak.Add(new PartRecord { Def = meadowsKeel, Shape = meadowsKeel.Shape, Z = forestKeel.Z - 0.25f, Creator = 42L });
            weak.Add(new PartRecord { Def = meadowsKeel, Shape = meadowsKeel.Shape, Z = forestKeel.Z + 0.25f, Creator = 42L });
            ShipStats weakStats = ShipStats.Compute(new ShipModel(weak), 300);
            Check(Has(weakStats, "$sb_problem_toolong"), $"the weakest keel piece sets the length limit ({weakStats.Length:0.0} m: {string.Join(", ", weakStats.Problems)})");

            Check(Has(ShipStats.Compute(new ShipModel(Records(0, 14f)), 20), "$sb_problem_toomany"), "a ship over the piece cap cannot launch");
            yield break;
        }

        private static int Count(PartGeometry g, MatKind kind) => g.Meshes.TryGetValue(kind, out MeshData m) ? m.Vertices.Count : 0;

        // How far the hull piece's planking stands out from the outline it is built on, at most.
        private static string TextureOf(MatKind kind, PartGeometry g) => ShipMaterials.Get(kind, g).mainTexture?.name ?? "none";

        // Triangles whose corners fall in different strips of the planks texture, or off it.
        private static int StripCrossings(MeshData mesh) {
            int crossing = 0;
            for (int t = 0; t + 2 < mesh.Triangles.Count; t += 3) {
                float[] v = { mesh.Uvs[mesh.Triangles[t]].y, mesh.Uvs[mesh.Triangles[t + 1]].y, mesh.Uvs[mesh.Triangles[t + 2]].y };
                if (v.Any(y => y <= 0f || y >= 1f) || v.Select(y => Mathf.FloorToInt(y * 4f)).Distinct().Count() > 1) {
                    crossing++;
                }
            }
            return crossing;
        }

        private static float Proud(ShipModel model, PartRecord hull) {
            float most = float.MinValue;
            foreach (Vector3 v in PartBuilder.Build(model, hull).Mesh(MatKind.Wood).Vertices) {
                Vector2[] outline = model.Outline(v.z);
                Vector2 point = new Vector2(Mathf.Abs(v.x), v.y);
                float nearest = float.MaxValue;
                float signed = 0f;
                for (int i = 1; i < outline.Length; i++) {
                    Vector2 a = outline[i - 1];
                    Vector2 ab = outline[i] - a;
                    if (ab.sqrMagnitude < 1e-8f) {
                        continue;
                    }
                    Vector2 d = point - (a + ab * Mathf.Clamp01(Vector2.Dot(point - a, ab) / ab.sqrMagnitude));
                    if (d.magnitude < nearest) {
                        nearest = d.magnitude;
                        signed = Vector2.Dot(d, new Vector2(ab.y, -ab.x).normalized);
                    }
                }
                most = Mathf.Max(most, signed);
            }
            return most;
        }

        // A problem carries its numbers after its token, as in "$sb_problem_toolong (11.2 / 8 m)".
        private static bool Has(ShipStats stats, string problem) => stats.Problems.Any(p => p.StartsWith(problem));

        private static float Health(BakedShip ship) => ship.Nview.GetZDO().GetFloat(ZDOVars.s_health, ship.GetComponent<WearNTear>().m_health);

        // Runs the game's Ashlands water damage once as if the ship were in the Ashlands ocean.
        private static float AshlandsDamage(BakedShip ship) {
            Vector3 ash = Vector3.zero;
            for (float z = -6000f; z > -15000f; z -= 250f) {
                if (WorldGenerator.GetAshlandsOceanGradient(new Vector3(0f, 0f, z)) > 1f) {
                    ash = new Vector3(0f, 0f, z);
                    break;
                }
            }
            float before = Health(ship);
            Transform t = ship.transform;
            Vector3 home = t.position;
            t.position = ash;
            typeof(Ship).GetMethod("TakeAshlandsDamage", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ship.GetComponent<Ship>(), new object[] { 1.5f });
            t.position = home;
            return before - Health(ship);
        }

        // Flying, so the camera stays where it is put over water or a slipway instead of falling or swimming.
        private static IEnumerator ShotFrom(Vector3 position, Vector3 lookAt, string name) {
            Player player = Player.m_localPlayer;
            if (player.InDebugFlyMode() == false) {
                AutoTest.RunCommand("fly");
            }
            yield return MoveTo(position, lookAt, false);
            AutoTest.Shot(name);
            yield return null;
            BakedShip ship = BakedShip.Instances.FirstOrDefault();
            MeshRenderer[] renderers = ship == null ? new MeshRenderer[0] : ship.GetComponentsInChildren<MeshRenderer>(true);
            AutoTest.Log($"{name}: camera at {GameCamera.instance.transform.position:F1} looking {GameCamera.instance.transform.forward:F2}, player at {player.transform.position:F1}, ship at {ship?.transform.position:F1}, "
                + $"ship meshes drawn {renderers.Count(r => r.isVisible)} of {renderers.Length}");
            if (player.InDebugFlyMode()) {
                AutoTest.RunCommand("fly");
            }
        }

        internal static Dictionary<string, int> CrateContents(Vector3 near, float radius, out int crates) {
            string loot = ZNetScene.instance.GetPrefab(ShipPrefab.PrefabName).GetComponent<Piece>().m_destroyedLootPrefab.name;
            Dictionary<string, int> totals = new Dictionary<string, int>();
            crates = 0;
            foreach (Container c in Object.FindObjectsByType<Container>(FindObjectsSortMode.None)) {
                if (Utils.GetPrefabName(c.gameObject) != loot || Vector3.Distance(Flat(c.transform.position), Flat(near)) > radius) {
                    continue;
                }
                crates++;
                foreach (ItemDrop.ItemData item in c.GetInventory().GetAllItems()) {
                    string name = item.m_dropPrefab != null ? item.m_dropPrefab.name : item.m_shared.m_name;
                    totals.TryGetValue(name, out int sum);
                    totals[name] = sum + item.m_stack;
                }
            }
            return totals;
        }

        // The materials a ship gives back and the cargo it carried, together in the crates near it.
        internal static Dictionary<string, int> WreckExpected(ShipModel model, float share, Dictionary<string, int> cargo) {
            Dictionary<string, int> expected = cargo == null ? new Dictionary<string, int>() : new Dictionary<string, int>(cargo);
            foreach ((string item, int amount) in ShipWreck.Materials(model, share)) {
                expected.TryGetValue(item, out int sum);
                expected[item] = sum + amount;
            }
            return expected;
        }

        private static void CheckCrates(ShipModel model, float share, Vector3 near, string what, Dictionary<string, int> cargo = null) {
            Dictionary<string, int> got = CrateContents(near, 40f, out int crates);
            Dictionary<string, int> expected = WreckExpected(model, share, cargo);
            AutoTest.Log($"{what}: {crates} crates holding {Show(got)}; expected {Show(expected)}");
            Check(crates > 0 && crates <= 12, $"{what} leaves a few floating crates ({crates})");
            Check(expected.Count > 0 && Same(got, expected), $"{what} gives back {share:P0} of the ship's materials{(cargo == null ? "" : " and all its cargo")}");
        }

        private static void RemoveCrates(Vector3 near) {
            string loot = ZNetScene.instance.GetPrefab(ShipPrefab.PrefabName).GetComponent<Piece>().m_destroyedLootPrefab.name;
            foreach (Container c in Object.FindObjectsByType<Container>(FindObjectsSortMode.None)) {
                if (Utils.GetPrefabName(c.gameObject) == loot && Vector3.Distance(Flat(c.transform.position), Flat(near)) < 40f) {
                    ZNetScene.instance.Destroy(c.gameObject);
                }
            }
        }

        private static IEnumerator WaitForBlueprintRelease() {
            float until = Time.time + 10f;
            while (BlueprintStore.Count > 0 && Time.time < until) {
                yield return new WaitForSeconds(0.25f);
            }
            Check(BlueprintStore.Count == 0, $"{BlueprintStore.Count} blueprints left once the ship is gone");
        }

        // The hauled-out Meadows ship goes back in the water, feels Ashlands water and is sunk by damage.
        internal static IEnumerator Wreck() {
            if (slipway == null || slipway.Parts.Count == 0) {
                AutoTest.Fail("no hauled-out ship to wreck");
                yield break;
            }
            yield return StandBeside();
            yield return LaunchFrom(slipway);
            BakedShip ship = BakedShip.Instances.FirstOrDefault();
            if (ship == null) {
                yield break;
            }
            Check(ship.GetComponent<Ship>().m_ashlandsReady == false, "a Meadows ship is not ready for Ashlands water");
            float burnt = AshlandsDamage(ship);
            Check(burnt > 0f, $"Ashlands water damages a Meadows ship ({burnt:0} damage)");
            Check(ship.Nview.GetZDO().GetLong(ZDOVars.s_creator) == Player.m_localPlayer.GetPlayerID(), "the ship carries its builder's name");

            ShipModel model = ship.Model;
            Vector3 at = ship.transform.position;
            Dictionary<string, int> cargo = Totals(new[] { Hold(ship).GetInventory() });
            Check(Same(cargo, Expected(true)), $"the relaunched ship carries the cargo again ({Show(cargo)})");
            WearNTear wear = ship.GetComponent<WearNTear>();
            Check(wear.m_destroyedEffect.m_effectPrefabs.All(e => e.m_prefab.GetComponentInChildren<Gibber>(true) == null), $"the ship does not break into Karve planks ({string.Join(", ", wear.m_destroyedEffect.m_effectPrefabs.Select(e => e.m_prefab.name))})");
            wear.ApplyDamage(Health(ship) + 100f, new HitData());
            yield return new WaitForSeconds(2f);
            Check(BakedShip.Instances.Count == 0, "the wrecked ship is gone");
            CheckCrates(model, Shipbuilder.ValConfig.WreckRefundShare.Value, at, "a wreck", cargo);
            yield return ShotFrom(at + slipway.transform.right * 8f + Vector3.up * 4f, at, "wreck crates");
            RemoveCrates(at);
            yield return WaitForBlueprintRelease();
        }

        internal static IEnumerator GreatSlipway() {
            Player player = Player.m_localPlayer;
            if (FindShore(player.transform.position, 20f, 64f, 5f, 3.5f, slipway?.transform.position, out Vector3 at, out Vector3 dir) == false) {
                AutoTest.Fail("no shore with deep water for the Great Slipway");
                yield break;
            }
            AutoTest.Log($"great slipway shore at {at:F1}, sea towards {dir:F2}");
            yield return Arrive(at - dir * 24f + Vector3.up * 3f, at);
            ClearAround(at, 40f);
            ClearShipbuilder(at, 60f);
            yield return new WaitForSeconds(1f);
            if (ZoneSystem.instance.GetGroundHeight(at, out float ground)) {
                at.y = ground;
            }
            GameObject placed = Object.Instantiate(ZNetScene.instance.GetPrefab(Slipway.GreatPrefabName), at, Quaternion.LookRotation(dir));
            placed.GetComponent<Piece>().SetCreator(player.GetPlayerID(), Splatform.PlatformManager.DistributionPlatform.LocalUser.PlatformUserID);
            yield return new WaitForSeconds(1f);
            great = placed.GetComponent<Slipway>();
            Check(great != null && Slipway.Instances.Contains(great) && Mathf.Approximately(great.Length, 42f), "the Great Slipway is placed and registered");
            Check(CraftingStation.HaveBuildStationInRange("$sb_slipway", great.transform.TransformPoint(0f, 0f, 18f)) != null, "the Great Slipway is a station for ship pieces along its whole length");
            Check(great.GetHoverName() == Localization.instance.Localize("$sb_slipway_great"), $"the Great Slipway names itself ({great.GetHoverName()})");
            yield return StudySteps.CameraShot(great.transform.TransformPoint(-14f, 6f, 8f), great.transform.TransformPoint(0f, 0f, 4f), "great slipway empty");
            yield return StudySteps.CameraShot(great.transform.TransformPoint(-10f, 3f, great.Length * 0.5f + 10f), great.transform.TransformPoint(0f, 0f, great.Length * 0.5f - 3f), "great slipway water end");

            yield return MoveTo(great.transform.TransformPoint(-10f, 2f, 0f), great.transform.TransformPoint(0f, 0f, 20f), false);
            AutoTest.RunCommand("sb-test-build DeepNorth");
            yield return new WaitForSeconds(3f);
            int expected = Shipbuilder.modules.Parts.ReferenceShip.Plan(TierRegistry.Keys.Length - 1, great.Length).Count;
            Check(great.Parts.Count == expected, $"{great.Parts.Count} of {expected} Deep North pieces on the Great Slipway");
            Check(great.Stats != null && great.Stats.CanLaunch && great.Stats.Length > 30f, $"the Deep North ship ({great.Stats?.Length:0.0} m) can launch ({string.Join(", ", great.Stats?.Problems ?? new List<string>())})");
            Check(great.Stats != null && great.Stats.AshlandsReady, "the slipway reports the Deep North ship ready for Ashlands water");
            Check(great.GetHoverText().Contains(Localization.instance.Localize("$sb_slipway_great")), "the hover text names the Great Slipway");
            Check(great.Stats != null && great.Stats.BarrelSlots == 80 && great.Stats.HoldSlots == Shipbuilder.ValConfig.MaxHoldSlots.Value, $"two Deep North barrels fill the hold up to its cap ({great.Stats?.HoldSlots} slots)");
            yield return MoveTo(great.transform.TransformPoint(-22f, 9f, -14f), great.transform.TransformPoint(0f, 2f, 0f), false);
            AutoTest.Shot("great slipway");

            yield return MoveTo(great.transform.TransformPoint(-10f, 2f, 0f), great.transform.TransformPoint(0f, 0f, 30f), false);
            yield return LaunchFrom(great);
            BakedShip ship = BakedShip.Instances.FirstOrDefault();
            if (ship == null) {
                yield break;
            }
            Check(ship.GetComponent<Ship>().m_ashlandsReady && ship.GetComponent<WearNTear>().m_ashDamageImmune, "the Deep North ship is set up for Ashlands water");
            float burnt = AshlandsDamage(ship);
            Check(burnt == 0f, $"Ashlands water does not hurt the Deep North ship ({burnt:0} damage)");
            yield return UnderSail(ship, great.transform.right);
            yield return ShotFrom(ship.transform.position + great.transform.right * 30f + Vector3.up * 10f, ship.transform.position, "deep north ship");
            yield return CrewSpots(ship);
        }

        // Masts by the length of the tier's longest ship, the main one tallest, each rigged down to both sides and
        // to the stems, and no room left for another.
        private static void Rig(int level, ShipTier tier, ShipModel model, ShipStats stats) {
            List<PartRecord> masts = model.Of(PartRole.Mast).OrderBy(m => m.Z).ToList();
            MastSize main = Masts.Size(model, model.MainMast);
            int want = level == 7 ? 3 : level >= 4 ? 2 : 1;
            float force = ShipHeader.ShipFields(ShipHeader.From(model, stats), stats)["m_sailForceFactor"];
            AutoTest.Log($"{tier.Key} rig: {masts.Count} masts of {stats.MastsAllowed} for {stats.Length:0.0} m; " + string.Join("; ", masts.Select(m => {
                MastSize s = Masts.Size(model, m);
                return $"{s.Role} at {m.Z:0.00} {s.Height:0.0} m tall, sail {s.SailWidth:0.0} x {s.SailHeight:0.0} m, turns up to {Masts.Turn(model, m):0} degrees";
            })) + $"; sail {stats.SailArea:0} m2, sail force {force:0.0000}");
            Check(masts.Count == want && stats.MastsAllowed == want, $"the largest {tier.Key} ship takes {want} masts ({masts.Count} of {stats.MastsAllowed} allowed)");
            Check(masts.Count(m => Masts.RoleOf(model, m) == MastRole.Main) == 1 && masts.All(m => m == model.MainMast || Masts.Size(model, m).Height < main.Height - 0.5f),
                $"the {tier.Key} main mast stands tallest");
            Check(Mathf.Abs(main.Height - Mathf.Min(tier.MaxLength * 0.31f + 5f, Masts.HeightFor(stats.Length))) < 0.01f, $"the {tier.Key} main mast is as tall as its ship's length sets ({main.Height:0.0} m)");
            if (level == 0) {
                Check(main.Height > 6.5f && main.Height < 9f, $"the Meadows mast is about as tall as the Karve's ({main.Height:0.0} m against 8.2 m)");
            } else if (level == TierRegistry.Keys.Length - 1) {
                Check(main.Height > 14f && main.Height < 18f, $"the Deep North main mast is about as tall as the Drakkar's ({main.Height:0.0} m against 16 m)");
            }
            float? another = PlacementPatch.Snap(model, 42f, PartCatalog.Get($"SB_Mast_{tier.Key}"), model.Mid, out string why);
            Check(another == null && why != null && why.StartsWith("$sb_msg_mastroom"), $"the {tier.Key} ship has no room for another mast ({why})");
            Check(masts.All(m => Masts.Turn(model, m) == 90f) == (want == 1) && masts.All(m => Masts.Turn(model, m) > 45f),
                $"{(want == 1 ? "a lone sail turns as far as the Karve's" : "sails beside each other stop short of turning square")}");

            foreach (PartRecord mast in masts) {
                PartGeometry look = PartBuilder.Build(model, mast);
                List<Vector3> rope = look.Meshes.TryGetValue(MatKind.Rope, out MeshData r) ? r.Vertices : new List<Vector3>();
                Vector2 side = model.Outline(Mathf.Clamp(mast.Z - 0.3f, model.KeelMin + 0.2f, model.KeelMax - 0.2f)).Last();
                Check(rope.Count > 0 && rope.Max(v => v.x) > side.x && rope.Min(v => v.x) < -side.x, $"the {tier.Key} {Masts.RoleOf(model, mast)} mast's shrouds reach both sides");
                if (mast == masts[masts.Count - 1]) {
                    Check(rope.Max(v => v.z) > model.BowTip - 0.6f, $"a stay runs from the {tier.Key} foremost mast to the bow");
                }
                if (mast == masts[0]) {
                    Check(rope.Min(v => v.z) < model.SternTip + 0.6f, $"a stay runs from the {tier.Key} aftmost mast to the stern");
                }
                PartRecord sail = model.Of(PartRole.Sail).First(s => Mathf.Abs(s.Z - mast.Z) < 0.05f);
                PartGeometry cloth = PartBuilder.Build(model, sail);
                Check(cloth.Braces.Count == 2 && cloth.Braces.All(b => Mathf.Abs(b.yard.y - Masts.Size(model, mast).Yard) < 0.01f && Mathf.Abs(b.side.y - model.Top(b.side.z)) < 0.1f),
                    $"the {tier.Key} {Masts.RoleOf(model, mast)} sail is braced from both ends of its yard down to the sides");
            }
            if (level == TierRegistry.Keys.Length - 1) {
                PartDef def = PartCatalog.Get($"SB_Mast_{tier.Key}");
                ShipModel four = new ShipModel(model.Parts.Append(new PartRecord { Def = def, Shape = def.Shape, Z = model.KeelMin + 1f }));
                Check(ShipStats.Compute(four, 300).Problems.Any(p => p.StartsWith("$sb_problem_masts")), "a ship with more masts than its length takes cannot launch");
                ShipModel crowded = new ShipModel(model.Parts.Where(p => p != masts[0]).Append(new PartRecord { Def = def, Shape = def.Shape, Z = masts[1].Z - Masts.Spacing * 0.5f }));
                Check(ShipStats.Compute(crowded, 300).Problems.Contains("$sb_problem_mastclose"), "a ship whose masts stand too close together cannot launch");
                PartDef meadows = PartCatalog.Get("SB_Mast_Meadows");
                ShipModel low = new ShipModel(model.Parts.Where(p => p != model.MainMast).Append(new PartRecord { Def = meadows, Shape = meadows.Shape, Z = model.MainMast.Z }));
                Check(Masts.Size(low, low.MainMast).Height <= meadows.Shape.MastHeight + 0.01f && low.Of(PartRole.Mast).All(m => Masts.Size(low, m).Height <= meadows.Shape.MastHeight + 0.01f),
                    "a Meadows main mast on a Deep North ship stays as tall as a Meadows mast can be, and the others below it");
            }
        }

        // Full sail with the wind 30 degrees off the bow, which turns the Karve's yard about 79 degrees (a wind
        // from astern leaves it square, one abeam turns it 67): on the three-masted Deep North ship each sail stops
        // short of the next one, and the braces follow the yards.
        private static IEnumerator UnderSail(BakedShip ship, Vector3 abeam) {
            Player player = Player.m_localPlayer;
            Ship vanilla = ship.GetComponent<Ship>();
            Rigidbody body = ship.GetComponent<Rigidbody>();
            Vector3 position = body.position;
            Quaternion rotation = body.rotation;
            EnvMan.instance.SetDebugWind(ship.transform.eulerAngles.y + 210f, 0.6f);
            yield return TakeHelm(ship);
            vanilla.Forward();
            vanilla.Forward();
            vanilla.Forward();
            yield return new WaitForSeconds(12f);
            ShipModel model = ship.Model;
            Transform t = ship.transform;
            float turned = Mathf.DeltaAngle(0f, (Quaternion.Inverse(t.rotation) * vanilla.m_mastObject.transform.rotation).eulerAngles.y);
            List<Transform> sails = t.Cast<Transform>().Where(c => c.name == "sb_sail").OrderBy(c => c.localPosition.z).ToList();
            List<float> turns = sails.Select(s => Mathf.DeltaAngle(0f, s.localEulerAngles.y)).ToList();
            List<float> limits = sails.Select(s => Masts.Turn(model, model.MastAt(s.localPosition.z))).ToList();
            AutoTest.Log($"under sail: the Karve's mast turned {turned:0} degrees, the sails {string.Join(", ", turns.Select(a => a.ToString("0")))} of up to {string.Join(", ", limits.Select(a => a.ToString("0")))}");
            Check(sails.Count == 3 && Mathf.Abs(turned) > limits.Max() && turns.Select((a, i) => Mathf.Abs(a - Mathf.Clamp(turned, -limits[i], limits[i])) < 0.5f).All(ok => ok),
                $"the Deep North ship's three sails turn with the wind as far as the masts beside them allow");
            List<Transform> braces = t.Cast<Transform>().Where(c => c.name == "sb_brace").ToList();
            bool tied = braces.Count == 6 && braces.All(b => {
                Vector3 end = b.localPosition + b.localRotation * Vector3.forward * b.localScale.z;
                return Mathf.Abs(end.y - model.Top(end.z)) < 0.15f && sails.Any(s => Mathf.Abs(b.localPosition.y - Masts.Size(model, model.MastAt(s.localPosition.z)).Yard) < 0.05f);
            });
            Check(tied, $"the {braces.Count} braces run from the turned yards' ends down to the sides");
            yield return StudySteps.CameraShot(t.position + abeam * 48f + Vector3.up * 14f, t.position + Vector3.up * 8f, "deep north under sail");
            yield return StudySteps.CameraShot(t.position + abeam * 18f + t.forward * 34f + Vector3.up * 20f, t.position + Vector3.up * 8f, "deep north under sail ahead");
            vanilla.Stop();
            player.AttachStop();
            EnvMan.instance.ResetDebugWind();
            yield return new WaitForSeconds(1f);
            StudySteps.Park(body, position - Vector3.up, rotation);
            yield return new WaitForSeconds(3f);
        }

        // On the Deep North ship: climb the bow's floor and hang on to its carving, take the raised helm and look
        // over the stern, and stand on the walkway to see over the side.
        private static IEnumerator CrewSpots(BakedShip ship) {
            Player player = Player.m_localPlayer;
            ShipModel model = ship.Model;
            Ship vanilla = ship.GetComponent<Ship>();
            Transform t = ship.transform;
            float center = model.Center;
            Vector3 At(float x, float y, float z) => t.TransformPoint(x, y, z - center);
            vanilla.Stop();

            Chair hold = ship.GetComponentsInChildren<Chair>().FirstOrDefault(c => c.m_name == "$ship_holdfast");
            Check(hold != null && hold.m_attachAnimation == "attach_dragon" && hold.gameObject.layer == LayerMask.NameToLayer("piece_nonsolid"), "the Deep North bow carries a hold-fast like the longship's");
            List<PartBuilder.Tread> treads = PartBuilder.EndTreads(model, true);
            if (hold != null && treads.Count > 0) {
                PartBuilder.Tread step = treads[treads.Count - 1];
                yield return StandOn(At(0f, step.Y + 0.4f, (step.Z0 + step.Z1) * 0.5f));
                Vector3 feet = t.InverseTransformPoint(player.transform.position);
                Check(player.GetStandingOnShip() == vanilla && Mathf.Abs(feet.y - step.Y) < 0.3f, $"a player stands on the top step of the bow's floor ({feet.y:0.00} m, step {step.Y:0.00} m)");
                hold.Interact(player, false, false);
                yield return new WaitForSeconds(1.5f);
                Check(player.IsAttached(), $"from there they take hold of the bow carving ({hold.m_useDistance:0.0} m reach)");
                yield return StudySteps.CameraShot(At(7f, step.Y + 2f, model.BowTip + 4f), hold.m_attachPoint.position + Vector3.up, "deep north holdfast");
                player.AttachStop();
                yield return new WaitForSeconds(1.5f);
                Check(player.GetStandingOnShip() == vanilla, "letting go puts them back on the bow's floor");
            }

            ShipControlls controls = ship.GetComponentInChildren<ShipControlls>();
            PartRecord helm = model.Of(PartRole.Helm).First();
            float seat = PartBuilder.HelmSeat(model, helm.Z);
            Vector3 attach = t.InverseTransformPoint(controls.m_attachPoint.position);
            Check(Mathf.Abs(attach.y - seat) < 0.02f && Mathf.Abs(attach.z - (helm.Z - center)) < 0.02f, $"the helm's seat stands on the Deep North helm, {seat - model.FloorAt(helm.Z):0.00} m above the floor");
            yield return StandOn(controls.m_attachPoint.position + Vector3.up * 0.5f + t.forward * 0.3f);
            controls.Interact(player, false, false);
            yield return new WaitForSeconds(1.5f);
            Check(player.IsAttachedToShip(), "the helmsman takes the raised helm");
            if (player.IsAttachedToShip()) {
                GameCamera camera = GameCamera.instance;
                typeof(GameCamera).GetField("m_distance", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(camera, 4f);
                player.SetMouseLookForward(true);
                yield return new WaitForSeconds(1.5f);
                player.SetMouseLookForward(true);
                yield return new WaitForSeconds(0.5f);
                Vector3 view = t.InverseTransformPoint(camera.transform.position);
                float hull = TopAt(model, view.z + center);
                Check(float.IsNaN(hull) || view.y > hull + 0.1f, float.IsNaN(hull)
                    ? $"from the helm the camera sits behind the stern's tip, clear of the hull, {view.y:0.00} m up"
                    : $"from the helm the camera looks over the stern ({view.y:0.00} m against the hull's {hull:0.00} m)");
                AutoTest.Shot("deep north helm view");
                player.AttachStop();
                yield return new WaitForSeconds(1f);
            }

            float mid = model.Mid;
            float walk = model.Top(mid) - ShipModel.LedgeBelowTop;
            float across = model.LedgeFront(mid) + model.LedgeWidth(mid) * 0.5f;
            yield return StandOn(At(across, walk + 0.3f, mid));
            Vector3 stood = t.InverseTransformPoint(player.transform.position);
            float eyes = t.InverseTransformPoint(player.m_eye.position).y - model.Top(mid);
            Check(player.GetStandingOnShip() == vanilla && Mathf.Abs(stood.y - walk) < 0.15f, $"a player stands on the Deep North walkway ({stood.y:0.00} m, walkway {walk:0.00} m)");
            Check(eyes > 0.3f, $"from the walkway they see over the side, eyes {eyes:0.00} m above the top edge");
            Look(At(across + 12f, walk + 1f, mid + 6f));
            yield return new WaitForSeconds(1f);
            AutoTest.Shot("deep north walkway");
        }

        // The top edge at z, along the keel or up the bow or stern; NaN past the tips.
        internal static float TopAt(ShipModel model, float z) {
            if (z >= model.KeelMin && z <= model.KeelMax) {
                return model.Top(z);
            }
            if (z > model.KeelMax && model.Bow != null && z <= model.BowTip) {
                return HullMath.EndEdge(model, true, (z - model.KeelMax) / model.Bow.Shape.BowLength).y;
            }
            if (z < model.KeelMin && model.Stern != null && z >= model.SternTip) {
                return HullMath.EndEdge(model, false, (model.KeelMin - z) / model.Stern.Shape.SternLength).y;
            }
            return float.NaN;
        }

        // The floor at z, along the keel or in the bow or stern; NaN where there is none.
        internal static float FloorAt(ShipModel model, float z) {
            if (z >= model.KeelMin && z <= model.KeelMax) {
                return model.FloorAt(z);
            }
            bool bow = z > model.KeelMax;
            foreach (PartBuilder.Tread step in PartBuilder.EndTreads(model, bow)) {
                if ((z - step.Z0) * (z - step.Z1) <= 0f) {
                    return step.Y;
                }
            }
            return float.NaN;
        }

        internal static IEnumerator TakeApart() {
            BakedShip ship = BakedShip.Instances.FirstOrDefault();
            if (ship == null || great == null) {
                AutoTest.Fail("no Deep North ship to take apart");
                yield break;
            }
            Player.m_localPlayer.AttachStop();
            yield return StandOn(ship.transform.TransformPoint(0f, ship.Header.DeckCenter.y + 0.6f, 0.5f));
            Check(ship.GetComponent<Ship>().IsPlayerInBoat(Player.m_localPlayer) && ship.GetComponent<Piece>().CanBeRemoved() == false, "a ship with someone aboard cannot be taken apart");
            yield return MoveTo(great.transform.TransformPoint(-10f, 2f, 0f), ship.transform.position, false);
            Check(ship.GetComponent<Ship>().IsPlayerInBoat(Player.m_localPlayer) == false && ship.GetComponent<Piece>().CanBeRemoved(), "with nobody aboard it can");
            ShipModel model = ship.Model;
            Vector3 at = ship.transform.position;
            ship.GetComponent<WearNTear>().Remove();
            yield return new WaitForSeconds(2f);
            Check(BakedShip.Instances.Count == 0, "the ship is taken apart");
            CheckCrates(model, 1f, at, "taking a ship apart");
            yield return ShotFrom(at + great.transform.right * 14f + Vector3.up * 5f, at, "take apart crates");
            yield return WaitForBlueprintRelease();
        }
    }
}
